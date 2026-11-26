package com.projectgraphite.duet.core.link

import android.Manifest
import android.annotation.SuppressLint
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothClass
import android.bluetooth.BluetoothManager
import android.bluetooth.BluetoothServerSocket
import android.bluetooth.BluetoothSocket
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.os.Build
import com.projectgraphite.duet.core.protocol.BLUETOOTH_SESSION_UUID
import com.projectgraphite.duet.core.protocol.BLUETOOTH_TRANSFER_UUID
import com.projectgraphite.duet.core.protocol.BluetoothState
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.io.Closeable
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Semaphore

@SuppressLint("MissingPermission")
class BluetoothBridge(private val context: Context) {
    private val adapter: BluetoothAdapter? = context.getSystemService(BluetoothManager::class.java)?.adapter
    private val bridging = Dispatchers.IO.limitedParallelism(SERVICES.size * (1 + 2 * MAX_BRIDGED))
    private val serviceSlots = List(SERVICES.size) { Semaphore(MAX_BRIDGED) }

    private val _state = MutableStateFlow(BluetoothState.Off)
    val state: StateFlow<BluetoothState> = _state.asStateFlow()

    private val _pairedWithComputer = MutableStateFlow(false)
    val pairedWithComputer: StateFlow<Boolean> = _pairedWithComputer.asStateFlow()

    private val _localPorts = ConcurrentHashMap.newKeySet<Int>()
    val localPorts: Set<Int> = _localPorts

    private var scope: CoroutineScope? = null
    private var port = 0
    @Volatile private var servers = emptyList<BluetoothServerSocket>()

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) = refresh()
    }

    private val permitted: Boolean
        get() = Build.VERSION.SDK_INT < Build.VERSION_CODES.S ||
            context.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED

    @Synchronized
    fun start(scope: CoroutineScope, port: Int) {
        this.scope = scope
        this.port = port
        context.registerReceiver(receiver, IntentFilter(BluetoothAdapter.ACTION_STATE_CHANGED))
        refresh()
    }

    @Synchronized
    fun stop() {
        scope = null
        context.unregisterReceiver(receiver)
        detach().forEach { it.close() }
    }

    @Synchronized
    fun refresh() {
        val bridgeScope = scope ?: return
        _pairedWithComputer.value = permitted && adapter?.bondedDevices.orEmpty().any { it.bluetoothClass?.majorDeviceClass == BluetoothClass.Device.Major.COMPUTER }
        val next = when {
            adapter == null -> BluetoothState.Unsupported
            !permitted -> BluetoothState.Denied
            !adapter.isEnabled -> BluetoothState.Off
            servers.isNotEmpty() -> BluetoothState.Ready
            else -> listen(adapter, bridgeScope)
        }
        if (next != BluetoothState.Ready) detach().let { open -> bridgeScope.launch { open.forEach { it.close() } } }
        _state.value = next
    }

    private fun listen(bluetooth: BluetoothAdapter, scope: CoroutineScope): BluetoothState {
        try {
            SERVICES.forEach { (name, uuid) -> servers += bluetooth.listenUsingRfcommWithServiceRecord(name, uuid) }
        } catch (notReady: IOException) {
            scope.launch {
                delay(RETRY_MILLIS)
                refresh()
            }
            return BluetoothState.Off
        }
        servers.forEachIndexed { service, server -> scope.launch(bridging) { accept(server, serviceSlots[service], scope) } }
        return BluetoothState.Ready
    }

    private suspend fun accept(server: BluetoothServerSocket, slots: Semaphore, scope: CoroutineScope) {
        while (server in servers) {
            val remote = try {
                server.accept()
            } catch (failed: IOException) {
                if (server in servers) delay(RETRY_MILLIS)
                continue
            }
            if (!slots.tryAcquire()) {
                remote.close()
                continue
            }
            scope.launch(bridging) {
                try {
                    bridge(remote)
                } finally {
                    slots.release()
                }
            }
        }
    }

    private suspend fun bridge(remote: BluetoothSocket) = remote.use {
        Socket().use { local ->
            local.bind(InetSocketAddress(InetAddress.getLoopbackAddress(), 0))
            _localPorts += local.localPort
            try {
                local.connect(InetSocketAddress(InetAddress.getLoopbackAddress(), port))
                splice(remote.inputStream, remote.outputStream, local.getInputStream(), local.getOutputStream(), LINGER_MILLIS)
            } finally {
                _localPorts -= local.localPort
            }
        }
    }

    private fun detach(): List<BluetoothServerSocket> {
        val open = servers
        servers = emptyList()
        return open
    }

    private companion object {
        val SERVICES = listOf("Duet" to BLUETOOTH_SESSION_UUID, "Duet transfer" to BLUETOOTH_TRANSFER_UUID)
        const val MAX_BRIDGED = 4
        const val RETRY_MILLIS = 1_000L
        const val LINGER_MILLIS = 10_000L
    }
}

suspend fun splice(remoteInput: InputStream, remoteOutput: OutputStream, localInput: InputStream, localOutput: OutputStream, linger: Long) {
    val ends = listOf<Closeable>(remoteInput, remoteOutput, localInput, localOutput)
    coroutineScope {
        val inbound = launch {
            try {
                remoteInput.copyTo(localOutput)
            } finally {
                ends.forEach(Closeable::close)
            }
        }
        launch {
            try {
                localInput.copyTo(remoteOutput)
                remoteOutput.flush()
                withTimeoutOrNull(linger) { inbound.join() }
            } finally {
                ends.forEach(Closeable::close)
            }
        }
    }
}

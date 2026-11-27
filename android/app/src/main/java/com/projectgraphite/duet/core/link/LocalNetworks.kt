package com.projectgraphite.duet.core.link

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

class LocalNetworks(context: Context) {
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)
    private val up = mutableSetOf<Network>()
    private var callbacks = emptyList<ConnectivityManager.NetworkCallback>()
    private val _available = MutableStateFlow(false)
    val available: StateFlow<Boolean> = _available.asStateFlow()

    @Synchronized
    fun hold() {
        callbacks = listOf(NetworkCapabilities.TRANSPORT_WIFI, NetworkCapabilities.TRANSPORT_ETHERNET).map { transport ->
            object : ConnectivityManager.NetworkCallback() {
                override fun onAvailable(network: Network) = changed { up += network }

                override fun onLost(network: Network) = changed { up -= network }
            }.also {
                connectivity.requestNetwork(
                    NetworkRequest.Builder().addTransportType(transport).removeCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET).build(),
                    it,
                )
            }
        }
    }

    @Synchronized
    fun release() {
        callbacks.forEach(connectivity::unregisterNetworkCallback)
        callbacks = emptyList()
        up.clear()
        _available.value = false
    }

    @Synchronized
    private fun changed(change: () -> Unit) {
        change()
        _available.value = up.isNotEmpty()
    }
}

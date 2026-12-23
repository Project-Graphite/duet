package com.projectgraphite.duet.core.link

import android.content.Context
import android.net.ConnectivityManager
import android.net.LinkProperties
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.net.Inet4Address

class LocalNetworks(context: Context) {
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)
    private val up = mutableMapOf<Network, String?>()
    private var callbacks = emptyList<ConnectivityManager.NetworkCallback>()
    private val _available = MutableStateFlow(false)
    val available: StateFlow<Boolean> = _available.asStateFlow()

    private val _address = MutableStateFlow<String?>(null)
    val address: StateFlow<String?> = _address.asStateFlow()

    private val _defaultNetwork = MutableStateFlow<Network?>(null)
    val defaultNetwork: StateFlow<Network?> = _defaultNetwork.asStateFlow()

    private val _defaultMetered = MutableStateFlow(false)
    val defaultMetered: StateFlow<Boolean> = _defaultMetered.asStateFlow()

    private val defaultCallback = object : ConnectivityManager.NetworkCallback() {
        override fun onCapabilitiesChanged(network: Network, capabilities: NetworkCapabilities) {
            _defaultMetered.value = !capabilities.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED)
            _defaultNetwork.value = network
        }

        override fun onLost(network: Network) {
            if (_defaultNetwork.compareAndSet(network, null)) _defaultMetered.value = false
        }
    }

    @Synchronized
    fun hold() {
        connectivity.registerDefaultNetworkCallback(defaultCallback)
        callbacks = listOf(NetworkCapabilities.TRANSPORT_WIFI, NetworkCapabilities.TRANSPORT_ETHERNET).map { transport ->
            object : ConnectivityManager.NetworkCallback() {
                override fun onAvailable(network: Network) = changed { up[network] = null }

                override fun onLinkPropertiesChanged(network: Network, link: LinkProperties) =
                    changed { up[network] = link.linkAddresses.map { it.address }.firstOrNull { it is Inet4Address }?.hostAddress }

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
        connectivity.unregisterNetworkCallback(defaultCallback)
        _defaultNetwork.value = null
        _defaultMetered.value = false
        callbacks.forEach(connectivity::unregisterNetworkCallback)
        callbacks = emptyList()
        changed(up::clear)
    }

    fun unmetered(network: Network) =
        connectivity.getNetworkCapabilities(network)?.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_METERED) == true

    @Synchronized
    private fun changed(change: () -> Unit) {
        change()
        _available.value = up.isNotEmpty()
        _address.value = up.values.firstNotNullOfOrNull { it }
    }
}

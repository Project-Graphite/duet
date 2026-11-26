package com.projectgraphite.duet.core.link

import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.net.NetworkRequest

class LocalNetworks(context: Context) {
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)
    private var callbacks = emptyList<ConnectivityManager.NetworkCallback>()

    @Synchronized
    fun hold() {
        callbacks = listOf(NetworkCapabilities.TRANSPORT_WIFI, NetworkCapabilities.TRANSPORT_ETHERNET).map { transport ->
            ConnectivityManager.NetworkCallback().also {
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
    }
}

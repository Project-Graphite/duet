package com.projectgraphite.duet.core.link

import android.content.Context
import android.os.Build
import android.provider.Settings
import com.projectgraphite.duet.BuildConfig
import com.projectgraphite.duet.core.protocol.Announce
import com.projectgraphite.duet.core.protocol.Welcome
import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface

fun InetAddress.isNearby() = isLinkLocalAddress || (this is Inet4Address && isSiteLocalAddress)

object DeviceInfo {
    fun name(context: Context): String {
        val resolver = context.contentResolver
        return listOf(
            { Settings.Global.getString(resolver, Settings.Global.DEVICE_NAME) },
            { Settings.Secure.getString(resolver, "bluetooth_name") },
        ).firstNotNullOfOrNull { lookup -> runCatching(lookup).getOrNull()?.takeIf { it.isNotBlank() } } ?: Build.MODEL
    }

    fun announce(context: Context, id: String, port: Int, disconnected: Boolean, resume: Boolean) =
        Announce(id, name(context), Build.MODEL, Build.MANUFACTURER, port, disconnected, resume)

    fun welcome(context: Context, id: String) =
        Welcome(id, name(context), Build.MODEL, Build.MANUFACTURER, Build.VERSION.RELEASE, Build.VERSION.SDK_INT, BuildConfig.VERSION_NAME)

    fun localIpv4Addresses(): Set<String> = NetworkInterface.getNetworkInterfaces().toList()
        .filter { it.isUp && !it.isLoopback }
        .flatMap { it.inetAddresses.toList() }
        .filterIsInstance<Inet4Address>()
        .mapNotNull { it.hostAddress }
        .toSet()
}

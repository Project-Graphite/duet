package com.projectgraphite.duet.core

import android.app.usage.NetworkStats
import android.app.usage.NetworkStatsManager
import android.content.Context
import android.net.ConnectivityManager
import android.os.Build
import android.os.Process
import androidx.annotation.RequiresApi
import java.time.LocalDate
import java.time.ZoneId

@RequiresApi(Build.VERSION_CODES.Q)
fun mobileBytesThisMonth(context: Context): Long {
    val start = LocalDate.now().withDayOfMonth(1).atStartOfDay(ZoneId.systemDefault()).toInstant().toEpochMilli()
    @Suppress("DEPRECATION")
    return context.getSystemService(NetworkStatsManager::class.java)
        .queryDetailsForUid(ConnectivityManager.TYPE_MOBILE, null, start, System.currentTimeMillis(), Process.myUid())
        .use { stats ->
            val bucket = NetworkStats.Bucket()
            generateSequence { bucket.takeIf { stats.getNextBucket(it) } }.sumOf { it.rxBytes + it.txBytes }
        }
}

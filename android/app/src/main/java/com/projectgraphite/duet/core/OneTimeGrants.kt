package com.projectgraphite.duet.core

import android.Manifest
import android.app.AppOpsManager
import android.content.Context
import android.content.pm.PackageManager
import android.os.Build
import android.os.Process
import android.provider.Settings

object OneTimeGrants {
    const val PROJECT_MEDIA = "android:project_media"

    fun projectMedia(context: Context): Boolean {
        val ops = context.getSystemService(AppOpsManager::class.java)
        @Suppress("DEPRECATION")
        val mode = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) ops.unsafeCheckOpNoThrow(PROJECT_MEDIA, Process.myUid(), context.packageName)
        else ops.checkOpNoThrow(PROJECT_MEDIA, Process.myUid(), context.packageName)
        return mode == AppOpsManager.MODE_ALLOWED
    }

    fun overlay(context: Context) = Settings.canDrawOverlays(context)

    fun secureSettings(context: Context) = context.checkSelfPermission(Manifest.permission.WRITE_SECURE_SETTINGS) == PackageManager.PERMISSION_GRANTED
}

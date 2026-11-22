package com.projectgraphite.duet

import android.app.Application
import android.content.Context
import com.projectgraphite.duet.link.DuetNotifications
import com.projectgraphite.duet.link.Link

class DuetApp : Application() {
    val link: Link by lazy { Link(this) }

    override fun onCreate() {
        super.onCreate()
        DuetNotifications.createChannels(this)
    }
}

val Context.link: Link get() = (applicationContext as DuetApp).link

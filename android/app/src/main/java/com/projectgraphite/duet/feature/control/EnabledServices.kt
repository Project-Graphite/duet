package com.projectgraphite.duet.feature.control

class EnabledServices(private val packageName: String, private val className: String) {
    fun lists(setting: String?) = entries(setting).any(::names)

    fun with(setting: String?): String = if (lists(setting)) setting.orEmpty() else (entries(setting) + "$packageName/$className").joinToString(":")

    fun without(setting: String?): String = entries(setting).filterNot(::names).joinToString(":")

    private fun entries(setting: String?) = if (setting.isNullOrEmpty()) emptyList() else setting.split(':')

    private fun names(entry: String): Boolean {
        val owner = entry.substringBefore('/', "")
        val service = entry.substringAfter('/', "")
        return owner == packageName && (service == className || service.startsWith('.') && owner + service == className)
    }
}

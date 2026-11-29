package com.projectgraphite.duet.feature.storage

import com.projectgraphite.duet.core.RouteKind
import com.projectgraphite.duet.core.NEEDS_LOCAL
import android.content.Intent
import android.os.Build
import android.os.Environment
import android.provider.Settings
import android.webkit.MimeTypeMap
import androidx.core.net.toUri
import com.projectgraphite.duet.core.Connection
import com.projectgraphite.duet.core.Feature
import com.projectgraphite.duet.core.FeatureCard
import com.projectgraphite.duet.core.FeatureHome
import com.projectgraphite.duet.core.FeatureHost
import com.projectgraphite.duet.core.LinkState
import com.projectgraphite.duet.core.Module
import com.projectgraphite.duet.core.Need
import com.projectgraphite.duet.core.TRANSFER_TIMEOUT_MILLIS
import com.projectgraphite.duet.core.Tone
import com.projectgraphite.duet.core.link.copyExactly
import com.projectgraphite.duet.core.link.writeMessage
import com.projectgraphite.duet.core.post
import com.projectgraphite.duet.core.protocol.Rejected
import com.projectgraphite.duet.core.protocol.decode
import com.projectgraphite.duet.core.refuse
import com.projectgraphite.duet.core.sendBytes
import com.projectgraphite.duet.ui.design.DuetIcons
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import java.io.File
import java.io.IOException
import java.util.UUID

class StorageFeature(private val host: FeatureHost) : Feature {
    private val context = host.context
    private val root: File = Environment.getExternalStorageDirectory()
    private val access = MutableStateFlow(allowed())
    private val asked = MutableStateFlow(false)
    @Volatile private var scope: CoroutineScope? = null

    override val module = Module("storage", "Phone storage", DuetIcons.folder)
    override val messageTypes = setOf("fsList", "fsRename", "fsDelete", "fsMkdir")
    override val connectionTypes = setOf("fsGet", "fsPut")

    override fun start(scope: CoroutineScope) {
        this.scope = scope
    }

    override fun stop() {
        scope = null
    }

    override fun refresh() {
        access.value = allowed()
    }

    override fun receive(type: String, body: JsonObject) {
        val linkScope = scope ?: return
        val away = host.connectedRoute.value == RouteKind.Relay
        if (!away && !allowed()) asked.value = true
        when (type) {
            "fsList" -> body.decode<FsList>().let { request -> linkScope.launch { host.post(if (away) FsListing(request.request, request.path, emptyList(), "needs-local") else list(request)) } }
            "fsRename" -> body.decode<FsRename>().let { request -> linkScope.launch { host.post(FsResult(request.request, if (away) "needs-local" else change { rename(request) })) } }
            "fsDelete" -> body.decode<FsDelete>().let { request -> linkScope.launch { host.post(FsResult(request.request, if (away) "needs-local" else change { delete(request.path) })) } }
            "fsMkdir" -> body.decode<FsMkdir>().let { request -> linkScope.launch { host.post(FsResult(request.request, if (away) "needs-local" else change { mkdir(request) })) } }
        }
    }
    override fun serve(type: String, body: JsonObject): suspend (Connection) -> Unit {
        if (type == "fsGet") {
            val request = body.decode<FsGet>()
            return { get(it, request.path) }
        }
        val request = body.decode<FsPut>()
        return { put(it, request) }
    }

    override val home: Flow<FeatureHome> = combine(host.status, access, asked) { link, allowed, wanted ->
        FeatureHome(
            card = FeatureCard(
                "Phone storage",
                when {
                    link.away -> NEEDS_LOCAL
                    Build.VERSION.SDK_INT < Build.VERSION_CODES.R -> "Needs Android 11"
                    !allowed -> "Needs access"
                    link.state != LinkState.Connected -> "Not connected"
                    else -> "Shared with your PC"
                },
                if (allowed && link.state == LinkState.Connected && !link.away) Tone.Live else Tone.Calm,
                detail = "Your PC can browse this phone's shared storage, copy files both ways, rename, and delete. Deleted items go to the \"$RECYCLE\" folder. App-private folders stay hidden.".takeUnless { link.away },
            ),
            needs = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                listOf(
                    Need(
                        "All files access",
                        "Lets your PC browse this phone's storage.",
                        onFirstUse = true,
                        wanted = wanted && !allowed,
                        granted = { Environment.isExternalStorageManager() },
                        open = { Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, "package:${it.packageName}".toUri()) },
                    ),
                )
            } else {
                emptyList()
            },
        )
    }

    private fun allowed() = Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && Environment.isExternalStorageManager()

    private fun list(request: FsList): FsListing {
        val folder = if (allowed()) resolve(root, request.path) else null
        val entries = folder?.takeIf { it.isDirectory }?.listFiles().orEmpty().sortedWith(compareBy<File>({ !it.isDirectory }, { it.name.lowercase() }))
        val range = page(entries.size, request.cursor, request.limit)
        return when {
            !allowed() -> FsListing(request.request, request.path, emptyList(), "no-access")
            folder == null || range == null -> FsListing(request.request, request.path, emptyList(), "invalid")
            !folder.isDirectory -> FsListing(request.request, request.path, emptyList(), "not-found")
            else -> FsListing(
                request.request, request.path,
                entries.slice(range).map { FsEntry(it.name, it.isDirectory, if (it.isDirectory) 0 else it.length(), it.lastModified()) },
                next = (range.last + 1).takeIf { it < entries.size }?.toString(),
            )
        }
    }

    private fun change(action: () -> String?): String? = if (!allowed()) "no-access" else action()

    private fun rename(request: FsRename): String? {
        val parts = segments(request.path) ?: return "invalid"
        if (protected(parts)) return "protected"
        val source = resolve(root, request.path)?.takeIf { it != root } ?: return "invalid"
        if (!validName(request.name)) return "invalid"
        val target = File(source.parentFile, request.name)
        return when {
            !source.exists() -> "not-found"
            target.exists() -> "exists"
            !source.renameTo(target) -> "failed"
            else -> null
        }
    }

    private fun delete(path: String): String? {
        val parts = segments(path) ?: return "invalid"
        if (protected(parts)) return "protected"
        val source = resolve(root, path)?.takeIf { it != root } ?: return "invalid"
        if (!source.exists()) return "not-found"
        if (inRecycle(parts)) return if (source.deleteRecursively()) null else "failed"
        val bin = File(root, RECYCLE).apply { mkdirs() }
        return if (source.renameTo(recycled(bin, source.name))) null else "failed"
    }

    private fun mkdir(request: FsMkdir): String? {
        if (protected(segments(request.path) ?: return "invalid")) return "protected"
        val parent = resolve(root, request.path) ?: return "invalid"
        if (!validName(request.name)) return "invalid"
        val folder = File(parent, request.name)
        return when {
            folder.exists() -> "exists"
            !folder.mkdir() -> "failed"
            else -> null
        }
    }

    private fun get(connection: Connection, path: String) {
        val file = if (allowed()) resolve(root, path) else null
        when {
            !allowed() -> connection.refuse("no-access")
            file == null -> connection.refuse("invalid")
            !file.isFile -> connection.refuse("not-found")
            file.length() > MAX_FILE_BYTES -> connection.refuse("too-large")
            else -> connection.sendBytes(mimeOf(file), file.length(), file.inputStream())
        }
    }

    private fun put(connection: Connection, request: FsPut) {
        connection.socket.soTimeout = TRANSFER_TIMEOUT_MILLIS
        val target = if (allowed()) resolve(root, request.path) else null
        val refusal = when {
            !allowed() -> "no-access"
            target == null || target == root -> "invalid"
            request.size !in 0..MAX_FILE_BYTES -> "too-large"
            target.exists() -> "exists"
            target.parentFile?.isDirectory != true -> "not-found"
            protected(segments(request.path).orEmpty()) -> "protected"
            target.parentFile!!.usableSpace < request.size + SPACE_MARGIN -> "no-space"
            else -> null
        }
        if (refusal != null) return connection.output.writeMessage(Rejected(refusal))
        val partial = File(target!!.parentFile, ".duet-${UUID.randomUUID()}.part")
        try {
            partial.outputStream().use { copyExactly(connection.input, it, request.size) }
            if (!partial.renameTo(target)) throw IOException("Could not name ${target.name}")
        } catch (failed: IOException) {
            partial.delete()
            return connection.output.writeMessage(Rejected("failed"))
        }
        connection.output.writeMessage(FsSaved())
    }

    private fun mimeOf(file: File) = MimeTypeMap.getSingleton().getMimeTypeFromExtension(file.extension.lowercase()) ?: "application/octet-stream"

    private companion object {
        const val SPACE_MARGIN = 64L * 1024 * 1024
        const val MAX_FILE_BYTES = 4L * 1024 * 1024 * 1024
    }
}

package com.projectgraphite.duet.ui.design

import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.LinkAnnotation
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextLinkStyles
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.withLink
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em

internal sealed interface Piece {
    data class Words(val text: String, val level: Int = 0) : Piece {
        val runs by lazy { runs(text) }
    }

    data class Point(val mark: String, val text: String, val depth: Int = 0) : Piece {
        val runs by lazy { runs(text) }
    }

    data class Code(val text: String) : Piece
    data class Quote(val pieces: List<Piece>) : Piece

    data class Grid(val rows: List<List<String>>) : Piece {
        val cells by lazy { rows.map { row -> row.map { runs(it) } } }
        val widest by lazy { rows.first().indices.map { column -> rows.maxOf { plain(it[column]).length } } }
    }

    data object Divide : Piece
}

internal data class Run(val text: String, val bold: Boolean = false, val leaning: Boolean = false, val struck: Boolean = false, val code: Boolean = false, val link: String? = null)

private val FENCE = Regex("""( *)(`{3,}|~{3,})[^`]*""")
private val TITLE = Regex(""" {0,3}(#{1,6}) +(.*?)(?: +#+)? *""")
private val DIVIDE = Regex(""" {0,3}([-*_])(?: *\1){2,} *""")
private val POINT = Regex("""( *)([-*+•]|\d{1,9}[.)]) +(.*)""")
private val TASK = Regex("""\[([ xX])] +(.*)""")
private val RULE = Regex(""" *\|? *:?-+:? *(?:\| *:?-+:? *)*\|? *""")
private val CELL = Regex("""(?<!\\)\|""")
private val MARKS = Regex(
    listOf(
        """\\(?<escaped>[!"#${'$'}%&'()*+,./:;<=>?@\[\]\\^_`{|}~-])""",
        """(?<ticks>`+)(?<code>.+?)(?<!`)\k<ticks>(?!`)""",
        """(?<image>!)?\[(?<label>(?:[^\[\]]|\[[^\[\]]*])*)]\((?<address><[^<>]*>|[^()\s]*(?:\([^()\s]*\)[^()\s]*)*)(?:\s+"[^"]*")?\)""",
        """\*\*(?=\S)(?<bold>.+?)(?<=\S)\*\*(?!\*)""",
        """(?<!\w)__(?=\S)(?<strong>.+?)(?<=\S)__(?!\w)""",
        """~~(?=\S)(?<struck>.+?)(?<=\S)~~""",
        """\*(?=[^\s*])(?<leaning>.+?)(?<=[^\s*])\*(?!\*)""",
        """(?<!\w)_(?=[^\s_])(?<slanted>.+?)(?<=[^\s_])_(?!\w)""",
        """<(?<pointed>https?://[^\s<>]+)>""",
        """(?<bare>https?://[^\s<>]*[^\s<>.,;:!?)\]'"*_`])""",
    ).joinToString("|"),
    RegexOption.DOT_MATCHES_ALL,
)

private fun cells(line: String) = line.trim().removePrefix("|").removeSuffix("|").split(CELL).map { it.trim().replace("\\|", "|") }

internal fun pieces(text: String): List<Piece> {
    val lines = text.lines()
    val found = mutableListOf<Piece>()
    val depths = ArrayDeque<Int>()
    var open = false
    var at = 0
    while (at < lines.size) {
        val line = lines[at++].replace("\t", "    ")
        val fence = FENCE.matchEntire(line)
        val title = TITLE.matchEntire(line)
        val point = POINT.matchEntire(line)
        val last = found.lastOrNull()
        when {
            line.isBlank() -> open = false
            fence != null -> {
                val (indent, mark) = fence.destructured
                val body = lines.drop(at).takeWhile { !it.trim().startsWith(mark) }
                at += body.size + 1
                found += Piece.Code(body.joinToString("\n") { it.removePrefix(indent) })
                open = false
            }
            title != null -> {
                found += Piece.Words(title.groupValues[2], title.groupValues[1].length)
                depths.clear()
                open = false
            }
            DIVIDE.matches(line) -> {
                found += Piece.Divide
                depths.clear()
                open = false
            }
            line.trimStart().startsWith(">") -> {
                val more = lines.drop(at).takeWhile { it.trimStart().startsWith(">") }
                at += more.size
                found += Piece.Quote(pieces((listOf(line) + more).joinToString("\n") { it.trimStart().removePrefix(">").removePrefix(" ") }))
                open = false
            }
            '|' in line && at < lines.size && '|' in lines[at] && RULE.matches(lines[at]) -> {
                val rows = lines.drop(at + 1).takeWhile { '|' in it }
                at += rows.size + 1
                val head = cells(line)
                found += Piece.Grid(listOf(head) + rows.map { row -> cells(row).let { cells -> head.indices.map { cells.getOrElse(it) { "" } } } })
                open = false
            }
            point != null -> {
                val (indent, mark, said) = point.destructured
                while (depths.isNotEmpty() && depths.last() > indent.length) depths.removeLast()
                if (depths.isEmpty() || depths.last() < indent.length) depths += indent.length
                val task = TASK.matchEntire(said)
                found += when {
                    task != null -> Piece.Point(if (task.groupValues[1] == " ") "○" else "✓", task.groupValues[2], depths.lastIndex)
                    else -> Piece.Point(if (mark.length > 1) mark else "•", said, depths.lastIndex)
                }
                open = true
            }
            open && last is Piece.Words -> found[found.lastIndex] = last.copy(text = "${last.text}\n${line.trim()}")
            open && last is Piece.Point -> found[found.lastIndex] = last.copy(text = "${last.text}\n${line.trim()}")
            line.startsWith("  ") && depths.isNotEmpty() -> {
                found += Piece.Point("", line.trim(), depths.lastIndex)
                open = true
            }
            else -> {
                depths.clear()
                found += Piece.Words(line.trim())
                open = true
            }
        }
    }
    return found
}

internal fun runs(text: String, like: Run = Run("")): List<Run> = buildList {
    var at = 0
    MARKS.findAll(text).forEach { match ->
        if (match.range.first > at) add(like.copy(text = text.substring(at, match.range.first)))
        at = match.range.last + 1
        val part = { name: String -> match.groups[name]?.value }
        val escaped = part("escaped")
        val code = part("code")
        val label = part("label")
        val web = part("pointed") ?: part("bare")
        when {
            escaped != null -> add(like.copy(text = escaped))
            code != null -> add(like.copy(text = if (code.startsWith(" ") && code.endsWith(" ") && code.isNotBlank()) code.substring(1, code.length - 1) else code, code = true))
            label != null -> addAll(runs(label, if (part("image") == null) like.copy(link = part("address")?.removeSurrounding("<", ">")) else like))
            web != null -> add(like.copy(text = web, link = like.link ?: web))
            else -> (part("bold") ?: part("strong"))?.let { addAll(runs(it, like.copy(bold = true))) }
                ?: part("struck")?.let { addAll(runs(it, like.copy(struck = true))) }
                ?: (part("leaning") ?: part("slanted"))?.let { addAll(runs(it, like.copy(leaning = true))) }
        }
    }
    if (at < text.length) add(like.copy(text = text.substring(at)))
}

internal fun List<Piece>.prepare(): Unit = forEach { piece ->
    when (piece) {
        is Piece.Words -> piece.runs
        is Piece.Point -> piece.runs
        is Piece.Quote -> piece.pieces.prepare()
        is Piece.Grid -> piece.cells to piece.widest
        is Piece.Code, Piece.Divide -> Unit
    }
}

private fun Piece.lines(): List<String> = when (this) {
    is Piece.Words -> listOf(text)
    is Piece.Point -> listOf(text)
    is Piece.Code -> listOf(text)
    is Piece.Quote -> pieces.flatMap { it.lines() }
    is Piece.Grid -> rows.map { it.joinToString("  ") }
    Piece.Divide -> emptyList()
}

internal fun plain(text: String) = pieces(text).joinToString("\n") { piece ->
    if (piece is Piece.Code) piece.text else piece.lines().joinToString("\n") { line -> runs(line).joinToString("") { it.text } }
}

internal fun inline(text: String, links: Boolean = false) = inline(runs(text), links, Color.Unspecified)

private fun inline(runs: List<Run>, links: Boolean, codeBackground: Color): AnnotatedString = buildAnnotatedString {
    runs.forEach { run ->
        val web = run.link?.takeIf { links && (it.startsWith("https://", ignoreCase = true) || it.startsWith("http://", ignoreCase = true)) }
        val style = SpanStyle(
            fontWeight = if (run.bold) FontWeight.Bold else null,
            fontStyle = if (run.leaning) FontStyle.Italic else null,
            fontFamily = if (run.code) FontFamily.Monospace else null,
            fontSize = if (run.code) 0.94.em else TextUnit.Unspecified,
            background = if (run.code) codeBackground else Color.Unspecified,
            textDecoration = if (run.struck) TextDecoration.LineThrough else if (web != null) TextDecoration.Underline else null,
        )
        if (web == null) withStyle(style) { append(run.text) } else withLink(LinkAnnotation.Url(web, TextLinkStyles(style))) { append(run.text) }
    }
}

@Composable
internal fun rememberInline(text: String) = rememberInline(remember(text) { runs(text) }, false)

@Composable
private fun rememberInline(runs: List<Run>, links: Boolean): AnnotatedString {
    val behind = Duet.colors.surfaceRaised
    return remember(runs, links, behind) { inline(runs, links, behind) }
}

@Composable
internal fun rememberPlain(text: String) = remember(text) { plain(text) }

@Composable
internal fun Markdown(text: String, links: Boolean = false) = Markdown(remember(text) { pieces(text) }, links)

@Composable
internal fun Markdown(pieces: List<Piece>, links: Boolean = false) = Column(Modifier.fillMaxWidth(), verticalArrangement = Arrangement.spacedBy(Space.s)) {
    pieces.forEach { Formatted(it, links) }
}

@Composable
private fun Formatted(piece: Piece, links: Boolean) {
    val colors = Duet.colors
    when (piece) {
        is Piece.Words -> Text(
            rememberInline(piece.runs, links),
            if (piece.level > 0) Modifier.padding(top = Space.s).semantics { heading() } else Modifier,
            style = if (piece.level == 0) TypeScale.body else if (piece.level < 3) TypeScale.headline else TypeScale.bodyStrong,
        )
        is Piece.Point -> Row(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}.padding(start = POINT_INDENT * piece.depth), horizontalArrangement = Arrangement.spacedBy(Space.s)) {
            Text(piece.mark, Modifier.widthIn(min = POINT_MARK), colors.textMuted, style = TypeScale.body)
            Text(rememberInline(piece.runs, links), Modifier.weight(1f), style = TypeScale.body)
        }
        is Piece.Code -> Box(Modifier.fillMaxWidth().clip(Shapes.medium).background(colors.surfaceRaised).horizontalScroll(rememberScrollState()).padding(Space.m)) {
            Text(piece.text, style = TypeScale.mono)
        }
        is Piece.Quote -> CompositionLocalProvider(LocalContentColor provides colors.textMuted) {
            Column(
                Modifier.fillMaxWidth().drawBehind {
                    val bar = QUOTE_BAR.toPx()
                    drawRect(colors.outlineStrong, Offset(if (layoutDirection == LayoutDirection.Rtl) size.width - bar else 0f, 0f), Size(bar, size.height))
                }.padding(start = Space.m),
                verticalArrangement = Arrangement.spacedBy(Space.s),
            ) { piece.pieces.forEach { Formatted(it, links) } }
        }
        is Piece.Grid -> Table(piece, links)
        Piece.Divide -> Box(Modifier.padding(vertical = Space.s).fillMaxWidth().height(1.dp).background(colors.outlineStrong))
    }
}

@Composable
private fun Table(grid: Piece.Grid, links: Boolean) {
    val colors = Duet.colors
    val wanted = remember(grid) { grid.widest.map { LETTER * it.coerceIn(SHORTEST_CELL, LONGEST_CELL) } }
    BoxWithConstraints(Modifier.fillMaxWidth().clip(Shapes.medium).background(colors.surfaceRaised)) {
        val gaps = Space.m * (wanted.size + 1)
        val whole = wanted.fold(gaps) { total, width -> total + width }
        val fits = wanted.size <= FITTED_COLUMNS || whole <= maxWidth
        val scale = if (fits) (maxWidth - gaps) / (whole - gaps) else 1f
        Column(Modifier.then(if (fits) Modifier else Modifier.horizontalScroll(rememberScrollState())).width(if (fits) maxWidth else whole)) {
            grid.cells.forEachIndexed { index, row ->
                if (index > 0) Box(Modifier.fillMaxWidth().height(1.dp).background(colors.outlineStrong))
                Row(Modifier.padding(horizontal = Space.m, vertical = Space.s), horizontalArrangement = Arrangement.spacedBy(Space.m)) {
                    row.forEachIndexed { column, cell -> Text(rememberInline(cell, links), Modifier.width(wanted[column] * scale), style = if (index == 0) TypeScale.label else TypeScale.small) }
                }
            }
        }
    }
}

private val POINT_INDENT = 20.dp
private val POINT_MARK = 14.dp
private val QUOTE_BAR = 3.dp
private val LETTER = 8.dp
private const val SHORTEST_CELL = 6
private const val LONGEST_CELL = 26
private const val FITTED_COLUMNS = 2

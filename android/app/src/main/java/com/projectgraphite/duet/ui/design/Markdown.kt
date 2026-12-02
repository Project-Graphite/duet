package com.projectgraphite.duet.ui.design

import androidx.compose.ui.text.AnnotatedString
import androidx.compose.ui.text.LinkAnnotation
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextLinkStyles
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.withLink
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.em

private val fenceMarker = Regex("^ {0,3}(`{3,}|~{3,})(.*)$")
private val heading = Regex("^ {0,3}#{1,6} +(.+?)(?: +#+)? *$")
private val bullet = Regex("^( *)(?:[-+*]) +(.+)$")
private val numbered = Regex("^( *)([0-9]{1,9})[.)] +(.+)$")
private val quote = Regex("^ {0,3}> ?(.*)$")
private val inline = Regex(
    """\\(?<escaped>[!"#${'$'}%&'()*+,./:;<=>?@\[\]\\^_`{|}~-])""" +
        """|(?<ticks>`+)(?<code>.+?)\k<ticks>(?!`)""" +
        """|(?<image>!)?\[(?<label>[^\[\]]+)]\((?<target>[^\s()]+)\)""" +
        """|(?<boldMarker>\*\*\*|___|\*\*|__)(?![\s*_])(?<bold>.+?)(?<!\s)\k<boldMarker>""" +
        """|(?<italicMarker>\*|(?<![\p{L}\p{N}])_)(?![\s*_])(?<italic>.+?)(?<!\s)\k<italicMarker>(?![\p{L}\p{N}])""" +
        """|~~(?<strike>\S(?:.*?\S)?)~~""",
)
private val webLink = Regex("https?://[^/\\s]+.*", RegexOption.IGNORE_CASE)
private val codeStyle = SpanStyle(fontFamily = FontFamily.Monospace, fontSize = 0.94.em)

internal fun markdown(source: String, links: Boolean = false, blocks: Boolean = true): AnnotatedString = buildAnnotatedString {
    if (!blocks) {
        appendInline(source, links)
        return@buildAnnotatedString
    }
    var fence: String? = null
    var lineBreak = false
    source.lineSequence().forEach { line ->
        val marker = fenceMarker.matchEntire(line)
        val activeFence = fence
        if (activeFence == null && marker != null && (marker.groupValues[1].startsWith('~') || '`' !in marker.groupValues[2])) {
            fence = marker.groupValues[1]
            return@forEach
        }
        if (activeFence != null && marker != null && marker.groupValues[1].startsWith(activeFence) && marker.groupValues[2].isBlank()) {
            fence = null
            return@forEach
        }
        if (lineBreak) append('\n')
        lineBreak = true
        if (activeFence == null) appendBlock(line, links) else withStyle(codeStyle) { append(line) }
    }
}

private fun AnnotatedString.Builder.appendBlock(line: String, links: Boolean) {
    heading.matchEntire(line)?.let {
        withStyle(SpanStyle(fontWeight = FontWeight.Bold, fontSize = 1.15.em)) { appendInline(it.groupValues[1], links) }
        return
    }
    bullet.matchEntire(line)?.let {
        append(it.groupValues[1] + "• ")
        appendInline(it.groupValues[2], links)
        return
    }
    numbered.matchEntire(line)?.let {
        append(it.groupValues[1] + it.groupValues[2] + ". ")
        appendInline(it.groupValues[3], links)
        return
    }
    quote.matchEntire(line)?.let {
        append("│ ")
        withStyle(SpanStyle(fontStyle = FontStyle.Italic)) { appendInline(it.groupValues[1], links) }
        return
    }
    appendInline(line, links)
}

private fun AnnotatedString.Builder.appendInline(text: String, links: Boolean, depth: Int = 0) {
    if (depth == 4) {
        append(text)
        return
    }
    var start = 0
    for (match in inline.findAll(text)) {
        append(text, start, match.range.first)
        val groups = match.groups
        val escaped = groups["escaped"]?.value
        val code = groups["code"]?.value
        val label = groups["label"]?.value
        val bold = groups["bold"]?.value
        val italic = groups["italic"]?.value
        when {
            escaped != null -> append(escaped)
            code != null -> withStyle(codeStyle) { append(code) }
            label != null -> {
                val target = groups["target"]?.value.orEmpty()
                if (links && groups["image"] == null && webLink.matches(target)) {
                    withLink(LinkAnnotation.Url(target, TextLinkStyles(SpanStyle(textDecoration = TextDecoration.Underline)))) {
                        appendInline(label, false, depth + 1)
                    }
                } else appendInline(label, false, depth + 1)
            }
            bold != null -> withStyle(SpanStyle(
                fontWeight = FontWeight.Bold,
                fontStyle = FontStyle.Italic.takeIf { groups["boldMarker"]?.value?.length == 3 },
            )) { appendInline(bold, links, depth + 1) }
            italic != null -> withStyle(SpanStyle(fontStyle = FontStyle.Italic)) { appendInline(italic, links, depth + 1) }
            else -> withStyle(SpanStyle(textDecoration = TextDecoration.LineThrough)) {
                appendInline(groups["strike"]?.value.orEmpty(), links, depth + 1)
            }
        }
        start = match.range.last + 1
    }
    append(text, start, text.length)
}

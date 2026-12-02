package com.projectgraphite.duet.feature.beacon

import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import com.projectgraphite.duet.ui.design.markdown
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class AgentMarkdownTest {
    @Test
    fun formatsHeadingsListsAndInlineStyles() {
        val text = markdown("# Plan\n\n- **Run** the `build`\n2) Review *output*\n> Keep a copy")
        assertEquals("Plan\n\n• Run the build\n2. Review output\n│ Keep a copy", text.text)
        assertTrue(text.spanStyles.any { text.text.substring(it.start, it.end) == "Run" && it.item.fontWeight == FontWeight.Bold })
        assertTrue(text.spanStyles.any { text.text.substring(it.start, it.end) == "build" && it.item.fontFamily == FontFamily.Monospace })
        assertTrue(text.spanStyles.any { text.text.substring(it.start, it.end) == "output" && it.item.fontStyle == FontStyle.Italic })
    }

    @Test
    fun keepsLiteralCodeAndIncompleteFormattingReadable() {
        assertEquals("Before\n\t# **literal**\nAfter **cut", markdown("Before\n```sh\n\t# **literal**\n```\nAfter **cut").text)
        assertEquals("*literal* and file_name.txt", markdown("\\*literal\\* and file_name.txt").text)
    }

    @Test
    fun activatesOnlyWebLinksInFullText() {
        val source = "[Guide](https://example.test) [File](file:///private) ![Image](https://example.test/image)"
        val text = markdown(source, links = true)
        assertEquals("Guide File Image", text.text)
        assertEquals(1, text.getLinkAnnotations(0, text.length).size)
        assertTrue(markdown(source).getLinkAnnotations(0, text.length).isEmpty())
    }

    @Test
    fun rendersOptionsWithoutChangingTheAnswerPayload() {
        val question = AgentQuestion("Proceed with `build`?", listOf("**Yes**", "No"), false)
        assertEquals("Yes", markdown(question.options.first(), blocks = false).text)
        assertEquals(mapOf("Proceed with `build`?" to "**Yes**"), answers(listOf(question), mapOf(0 to setOf("**Yes**"))))
    }
}

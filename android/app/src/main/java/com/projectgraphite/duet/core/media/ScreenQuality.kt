package com.projectgraphite.duet.core.media

import android.content.Context
import com.projectgraphite.duet.R
import com.projectgraphite.duet.core.choice
import com.projectgraphite.duet.core.pick

internal fun screenQualitySettings(context: Context, prefix: String) = listOf(
    pick(
        "$prefix.fps", context.getString(R.string.screen_smoothness), choice("auto", context.getString(R.string.screen_auto)),
        choice("auto", context.getString(R.string.screen_auto)), choice(30, "30"), choice(60, "60"), choice(90, "90"), choice(120, "120"),
    ),
    pick(
        "$prefix.size", context.getString(R.string.screen_sharpness), choice(1920, "1920"),
        choice(1280, "1280"), choice(1920, "1920"), choice(2560, "2560"), choice("native", context.getString(R.string.screen_native)),
    ),
    pick(
        "$prefix.quality", context.getString(R.string.screen_quality), choice("balanced", context.getString(R.string.screen_quality_balanced)),
        choice("saver", context.getString(R.string.screen_quality_saver)), choice("balanced", context.getString(R.string.screen_quality_balanced)), choice("high", context.getString(R.string.screen_quality_high)),
    ),
)

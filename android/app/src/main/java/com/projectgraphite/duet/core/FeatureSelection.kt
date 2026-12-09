package com.projectgraphite.duet.core

import androidx.annotation.StringRes
import kotlinx.serialization.Serializable

class FeatureChoice(val id: String, @StringRes val title: Int, val entryPoints: List<Class<*>> = emptyList())

class Offered<out T : Feature>(val feature: T, val choice: FeatureChoice? = null)

class Composition(val choices: List<FeatureChoice>, val features: List<Offered<Feature>>)

fun <T : Feature> FeatureChoice.offer(host: FeatureHost, build: (FeatureHost) -> T) = Offered(build(host.limitedTo(this)), this)

@Serializable
data class FeatureSelection(val only: Boolean = false, val selected: Set<String> = emptySet(), val changed: Long = 0, val t: String = "features") {
    fun includes(choice: FeatureChoice?) = choice == null || !only || choice.id in selected

    fun limited(only: Boolean, choices: List<FeatureChoice>, now: Long) = copy(
        only = only,
        selected = if (only && choices.none { it.id in selected }) choices.map(FeatureChoice::id).toSet() else selected,
        changed = maxOf(now, changed + 1),
    )

    fun selecting(choice: FeatureChoice, on: Boolean, now: Long) =
        copy(selected = if (on) selected + choice.id else selected - choice.id, changed = maxOf(now, changed + 1))

    fun newest(other: FeatureSelection) = if (other.changed > changed) other else this
}

fun entryPoints(choices: List<FeatureChoice>, selection: FeatureSelection): Map<Class<*>, Boolean> =
    choices.flatMap { choice -> choice.entryPoints.map { it to selection.includes(choice) } }
        .groupBy({ it.first }, { it.second })
        .mapValues { (_, wanted) -> wanted.any { it } }

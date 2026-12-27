package com.projectgraphite.duet.core

import androidx.annotation.StringRes
import kotlinx.serialization.Serializable

class FeatureChoice(val id: String, @StringRes val title: Int, val entryPoints: List<Class<*>> = emptyList())

class Offered<out T : Feature>(val feature: T, val choice: FeatureChoice? = null)

class Composition(val choices: List<FeatureChoice>, val features: List<Offered<Feature>>, val olderChoices: Set<String> = emptySet())

fun <T : Feature> FeatureChoice.offer(host: FeatureHost, build: (FeatureHost) -> T) = Offered(build(host.limitedTo(this)), this)

@Serializable
data class FeatureSelection(val only: Boolean = false, val selected: Set<String> = emptySet(), val changed: Long = 0, val t: String = "features") {
    fun includes(choice: FeatureChoice?) = choice == null || !only || choice.id in selected

    fun selecting(choice: FeatureChoice, on: Boolean, choices: List<FeatureChoice>, now: Long): FeatureSelection {
        val all = choices.map(FeatureChoice::id)
        val before = if (only) selected else all.toSet()
        val next = if (on) before + choice.id else before - choice.id
        return copy(only = !next.containsAll(all), selected = next, changed = maxOf(now, changed + 1))
    }

    fun newest(other: FeatureSelection) = if (other.changed > changed) other else this
}

fun entryPoints(choices: List<FeatureChoice>, selection: FeatureSelection): Map<Class<*>, Boolean> =
    choices.flatMap { choice -> choice.entryPoints.map { it to selection.includes(choice) } }
        .groupBy({ it.first }, { it.second })
        .mapValues { (_, wanted) -> wanted.any { it } }

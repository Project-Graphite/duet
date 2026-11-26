package com.projectgraphite.duet.core.protocol

import com.projectgraphite.duet.core.Feature

class MessageRegistry(features: List<Feature>) {
    val sessionMessages = owners(features, Feature::messageTypes)
    val connections = owners(features, Feature::connectionTypes)
    val streams = owners(features, Feature::streamTypes)
    val intentActions = owners(features, Feature::actions)

    private fun owners(features: List<Feature>, types: (Feature) -> Set<String>): Map<String, Feature> {
        val claims = features.flatMap { feature -> types(feature).map { it to feature } }
        return claims.toMap().also { check(it.size == claims.size) { "Two features claim the same type" } }
    }
}

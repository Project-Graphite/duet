-keepattributes *Annotation*, InnerClasses
-dontnote kotlinx.serialization.**
-keepclassmembers @kotlinx.serialization.Serializable class com.projectgraphite.duet.** {
    *** Companion;
    kotlinx.serialization.KSerializer serializer(...);
}
-keep,includedescriptorclasses class com.projectgraphite.duet.**$$serializer { *; }
-keepnames class * implements com.projectgraphite.duet.core.Feature

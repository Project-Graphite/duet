plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.kotlin.serialization)
}

val appVersionName = (findProperty("versionName") as String?) ?: "0.0.0"
val appVersionCode = appVersionName.split(".").map { it.toInt() }.let { (major, minor, patch) -> (major * 1_000_000 + minor * 1_000 + patch).coerceAtLeast(1) }
val keystorePath: String? = System.getenv("ANDROID_KEYSTORE_PATH")
val repository: File = rootDir.parentFile

abstract class CopyLegal : DefaultTask() {
    @get:InputFiles
    abstract val texts: ConfigurableFileCollection

    @get:OutputDirectory
    abstract val output: DirectoryProperty

    @TaskAction
    fun copy() {
        val folder = output.get().asFile.resolve("legal")
        folder.deleteRecursively()
        folder.mkdirs()
        texts.files.forEach { it.copyTo(folder.resolve(it.name)) }
    }
}

val copyLegal = tasks.register<CopyLegal>("copyLegal") {
    texts.from(listOf("LICENSE", "NOTICE", "PRIVACY.md", "TERMS.md", "legal/Apache-2.0.txt").map(repository::resolve))
}

android {
    namespace = "com.projectgraphite.duet"
    compileSdk {
        version = release(37) { minorApiLevel = 1 }
    }

    defaultConfig {
        applicationId = "com.projectgraphite.duet"
        minSdk = 26
        targetSdk = 37
        versionCode = appVersionCode
        versionName = appVersionName
    }

    signingConfigs {
        if (keystorePath != null) {
            create("release") {
                storeFile = file(keystorePath)
                storePassword = System.getenv("ANDROID_KEYSTORE_PASSWORD")
                keyAlias = System.getenv("ANDROID_KEY_ALIAS")
                keyPassword = System.getenv("ANDROID_KEY_PASSWORD")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            if (keystorePath != null) signingConfig = signingConfigs.getByName("release")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    buildFeatures {
        compose = true
        buildConfig = true
    }
}

androidComponents {
    onVariants { variant -> variant.sources.assets?.addGeneratedSourceDirectory(copyLegal, CopyLegal::output) }
}

dependencies {
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.ui)
    implementation(libs.compose.foundation)
    implementation(libs.compose.material3)
    implementation(libs.kotlinx.serialization.json)
    implementation(libs.kotlinx.coroutines.android)
    testImplementation(libs.junit)
}

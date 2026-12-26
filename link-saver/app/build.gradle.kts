import java.net.URI
import java.security.MessageDigest

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    id("org.jetbrains.kotlin.plugin.compose")
}

// The library carries yt-dlp 2025.11.12, which is too old for YouTube. This newer one takes its place:
// a resource of the app wins over the library's resource of the same name (raw/ytdlp).
val engineVersion = "2026.12.12"
val engineSha256 = "64dc23fcd1838b1c085d20b4e60c63add7d8847f93348f58f28dc91ddf9a07cf"

abstract class FetchEngine : DefaultTask() {
    @get:Input abstract val version: Property<String>
    @get:Input abstract val sha256: Property<String>
    @get:OutputDirectory abstract val out: DirectoryProperty

    @TaskAction fun run() {
        val bytes = URI("https://github.com/yt-dlp/yt-dlp/releases/download/${version.get()}/yt-dlp").toURL().readBytes()
        val sum = MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }
        check(sum == sha256.get()) { "yt-dlp ${version.get()} has checksum $sum" }
        out.get().dir("raw").asFile.apply { mkdirs() }.resolve("ytdlp").writeBytes(bytes)
    }
}

// The signing key is never in the repository: its place comes from ~/.gradle/gradle.properties.
val keyFile = providers.gradleProperty("saver.key.file").orNull

android {
    namespace = "app.mewander.saver"
    compileSdk = 36
    buildToolsVersion = "36.0.0"

    defaultConfig {
        applicationId = "app.mewander.saver"
        minSdk = 26
        targetSdk = 36
        versionCode = 2
        versionName = "0.2"
        buildConfigField("String", "ENGINE", "\"$engineVersion\"")
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }
    signingConfigs {
        if (keyFile != null) create("own") {
            storeFile = file(keyFile)
            storePassword = providers.gradleProperty("saver.key.password").get()
            keyAlias = "saver"
            keyPassword = storePassword
        }
    }
    buildTypes {
        // The phone gets arm64 only: the engine is about 54 MB for each kind of chip.
        release {
            ndk { abiFilters += "arm64-v8a" }
            signingConfig = signingConfigs.findByName("own")
        }
        debug { ndk { abiFilters += "x86_64" } }
    }
    // The engine's programs are run as files, so they have to be unpacked when the app is installed.
    packaging {
        jniLibs {
            useLegacyPackaging = true
            keepDebugSymbols += "**/*.so"
        }
    }
    buildFeatures { compose = true; buildConfig = true }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    lint { checkReleaseBuilds = false }
}

kotlin { compilerOptions { jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17) } }

val fetchEngine = tasks.register<FetchEngine>("fetchEngine") {
    version.set(engineVersion)
    sha256.set(engineSha256)
}
androidComponents.onVariants { it.sources.res?.addGeneratedSourceDirectory(fetchEngine, FetchEngine::out) }

dependencies {
    implementation("io.github.junkfood02.youtubedl-android:library:0.18.1")
    implementation("io.github.junkfood02.youtubedl-android:ffmpeg:0.18.1")
    implementation(platform("androidx.compose:compose-bom:2025.10.01"))
    implementation("androidx.compose.material3:material3")
    implementation("androidx.activity:activity-compose:1.11.0")
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20240303")
    androidTestImplementation("androidx.test:runner:1.7.0")
    androidTestImplementation("androidx.test.ext:junit:1.3.0")
}

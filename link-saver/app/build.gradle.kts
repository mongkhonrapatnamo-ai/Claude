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

// The engine for pictures, gallery-dl, and what it needs, as they lie on PyPI. The app unpacks them (Pictures.kt).
val picturesVersion = "1.32.23"
val pictureWheels = mapOf(
    "c4/df/eff64daee42cf54a4227942410e36123fd9f1facca3b9b21dbc3508fafd5/gallery_dl-$picturesVersion-py3-none-any.whl" to "f21e8e5f821e631f5c0e4a38fb33603ce5c00a7cb7ff16866327296133eeac8c",
    "a0/f4/c67b0b3f1b9245e8d266f0f112c500d50e5b4e83cb6f3b71b6528104182a/requests-2.34.2-py3-none-any.whl" to "2a0d60c172f83ac6ab31e4554906c0f3b3588d37b5cb939b1c061f4907e278e0",
    "2a/6c/4df62db7d535c9b55abf7dfc92f86f15234eb82f7f45ce9ffc2be9f70743/urllib3-2.8.1-py3-none-any.whl" to "12e17a1ecf5a4b92c85b50e43c624b039033bf0ffadb98f77cd8e53fa57b0435",
    "6d/39/5eec3296860b94ac20bb8ed807725b88f6adfab3f343df592afd975f5f86/certifi-2026.11.20-py3-none-any.whl" to "7422df25243767b9877031a2248cb14d09ddac9beee846f4cef3d5c9191d488f",
    "30/a7/caf58945e4b58d65a2e1600a58874c054186ed409c4ea39de423a0862dcb/idna-3.22-py3-none-any.whl" to "31a31af1332d71003834bba75d6ace36b5c68932a27e803d745d3fb0e78988e4",
    "d2/0d/07ab8eb9b7015274353eac2add4067bde1ab1b51912bbae505392905eedd/charset_normalizer-3.5.3-py3-none-any.whl" to "96e268b0cbda016ac519513294fcd17032264085b600abaac58b93049477e132")

abstract class FetchWheels : DefaultTask() {
    @get:Input abstract val wheels: MapProperty<String, String>
    @get:OutputDirectory abstract val out: DirectoryProperty

    @TaskAction fun run() {
        val dir = out.get().dir("pictures").asFile.apply { deleteRecursively(); mkdirs() }
        for ((place, sha256) in wheels.get()) {
            val bytes = URI("https://files.pythonhosted.org/packages/$place").toURL().readBytes()
            val sum = MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }
            check(sum == sha256) { "$place has checksum $sum" }
            dir.resolve(place.substringAfterLast('/')).writeBytes(bytes)
        }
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
        versionCode = 3
        versionName = "0.3"
        buildConfigField("String", "ENGINE", "\"$engineVersion\"")
        buildConfigField("String", "PICTURES", "\"$picturesVersion\"")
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
val fetchWheels = tasks.register<FetchWheels>("fetchWheels") { wheels.set(pictureWheels) }
androidComponents.onVariants {
    it.sources.res?.addGeneratedSourceDirectory(fetchEngine, FetchEngine::out)
    it.sources.assets?.addGeneratedSourceDirectory(fetchWheels, FetchWheels::out)
}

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

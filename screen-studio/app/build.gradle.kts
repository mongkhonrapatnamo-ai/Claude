plugins { id("com.android.application") }
// The app: thin Kotlin around libsalt.so. Build that one first, with tools/build-engine.sh.
android {
    namespace = "app.saltpaper.shell"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        // the id of prototype R: the app takes its place, with everything that was made in it
        applicationId = "app.saltpaper.r"; minSdk = 31; targetSdk = 37; versionCode = 2; versionName = "0.2"
        ndk { abiFilters += (findProperty("abis") as String? ?: "arm64-v8a").split(",") }
    }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
}
dependencies {
    // writes the small drawing programs of moving widgets; the player is part of Android itself
    implementation("androidx.compose.remote:remote-creation-android:1.0.0-alpha26")
    implementation("androidx.compose.remote:remote-creation-core:1.0.0-alpha26")
    implementation("androidx.compose.remote:remote-core:1.0.0-alpha26")
}

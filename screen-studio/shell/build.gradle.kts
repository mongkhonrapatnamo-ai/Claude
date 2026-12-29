plugins { id("com.android.library") }
android {
    namespace = "app.saltpaper.shell"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig { minSdk = 31 }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
}
dependencies {
    // writes the small drawing programs of moving widgets; the player is part of Android itself
    implementation("androidx.compose.remote:remote-creation-android:1.0.0-alpha26")
    implementation("androidx.compose.remote:remote-creation-core:1.0.0-alpha26")
    implementation("androidx.compose.remote:remote-core:1.0.0-alpha26")
}

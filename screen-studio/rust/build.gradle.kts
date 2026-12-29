plugins { id("com.android.application") }
android {
    namespace = "app.saltpaper.rust"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig {
        applicationId = "app.saltpaper.r"; minSdk = 31; targetSdk = 37; versionCode = 1; versionName = "0.1"
        ndk { abiFilters += (findProperty("abis") as String? ?: "arm64-v8a").split(",") }
    }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
}
dependencies { implementation(project(":shell")) }

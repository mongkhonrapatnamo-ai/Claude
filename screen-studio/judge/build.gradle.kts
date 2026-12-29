plugins { id("com.android.application") }
android {
    namespace = "app.saltpaper.judge"
    compileSdk { version = release(37) { minorApiLevel = 2 } }
    defaultConfig { applicationId = "app.saltpaper.judge"; minSdk = 31; targetSdk = 37; versionCode = 1; versionName = "0.1" }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    sourceSets["main"].assets.directories.add("../shell/src/main/assets/font")
}
dependencies {
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20261213")
}

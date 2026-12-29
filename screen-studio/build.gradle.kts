import com.android.build.api.dsl.ApplicationExtension

buildscript { dependencies { classpath("org.jetbrains.kotlin:kotlin-gradle-plugin:2.5.0") } }
plugins {
    id("com.android.application") version "9.5.3" apply false
    id("com.android.library") version "9.5.3" apply false
    id("org.jetbrains.kotlin.plugin.compose") version "2.5.0" apply false
}

// The three apps are made ready for use in the same way. The signing key stays outside this folder: SALT_KEY is its path, SALT_PASS the file with its password.
subprojects { plugins.withId("com.android.application") { extensions.configure<ApplicationExtension> {
    val key = System.getenv("SALT_KEY")
    val own = if (key == null) signingConfigs.getByName("debug") else signingConfigs.create("own") { storeFile = file(key); keyAlias = "mewander"; File(System.getenv("SALT_PASS")).readText().trim().let { storePassword = it; keyPassword = it } }
    buildTypes.getByName("release") { isMinifyEnabled = true; proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt")); signingConfig = own }
} } }

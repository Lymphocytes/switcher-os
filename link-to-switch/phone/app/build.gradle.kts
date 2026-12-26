plugins { id("com.android.application"); kotlin("android"); kotlin("plugin.compose") }

val keys = file(System.getenv("LTS_KEYSTORE") ?: "/none")

android {
    namespace = "os.switcher.link.app"
    compileSdk = 36
    defaultConfig { applicationId = "os.switcher.link"; minSdk = 29; targetSdk = 36; versionCode = 3; versionName = "1.2" }
    signingConfigs { if (keys.exists()) create("own") { storeFile = keys; storePassword = System.getenv("LTS_KEYPASS"); keyAlias = "link"; keyPassword = System.getenv("LTS_KEYPASS") } }
    buildTypes {
        release { isMinifyEnabled = true; isShrinkResources = true; proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "keep.pro"); signingConfig = signingConfigs.findByName("own") }
    }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    buildFeatures { compose = true; buildConfig = true }
    testOptions { unitTests { isIncludeAndroidResources = true; all { it.systemProperty("robolectric.dependency.repo.url", "https://maven-central.storage-download.googleapis.com/maven2") } } }
    packaging { resources.excludes += setOf("META-INF/*.kotlin_module", "META-INF/versions/**", "kotlin/**", "DebugProbesKt.bin") }
    dependenciesInfo { includeInApk = false }
    lint { abortOnError = true; disable += setOf("GradleDependency", "NewerVersionAvailable", "AndroidGradlePluginVersion", "OldTargetApi") }
}
kotlin { compilerOptions { jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17) } }

dependencies {
    implementation(project(":core"))
    implementation(platform("androidx.compose:compose-bom:2025.12.01"))
    implementation("androidx.compose.ui:ui"); implementation("androidx.compose.foundation:foundation")
    implementation("androidx.activity:activity-compose:1.12.4")
    implementation("androidx.core:core-ktx:1.17.0")
    implementation("androidx.camera:camera-camera2:1.5.2"); implementation("androidx.camera:camera-lifecycle:1.5.2"); implementation("androidx.camera:camera-view:1.5.2")
    implementation("com.google.zxing:core:3.5.4")
    testImplementation(kotlin("test-junit")); testImplementation("junit:junit:4.13.2"); testImplementation("org.robolectric:robolectric:4.16.1")
    testImplementation("androidx.compose.ui:ui-test-junit4"); debugImplementation("androidx.compose.ui:ui-test-manifest")
}

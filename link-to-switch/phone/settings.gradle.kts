pluginManagement { repositories { google(); maven("https://repo1.maven.org/maven2"); gradlePluginPortal { content { includeGroupByRegex("org[.]jetbrains[.]kotlin[.].*") } } } }
dependencyResolutionManagement { repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS); repositories { google(); maven("https://maven-central.storage-download.googleapis.com/maven2"); maven("https://repo1.maven.org/maven2") } }
rootProject.name = "LinkToSwitch"
include(":core", ":app", ":pretend")

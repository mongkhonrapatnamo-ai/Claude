pluginManagement { repositories { google(); mavenCentral(); gradlePluginPortal() } }
dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories { google(); mavenCentral() }
}
rootProject.name = "screen-studio"
include(":app")                                          // the app itself, with engine/ inside
include(":shell", ":kotlin", ":rust", ":judge")         // the two prototypes and what compared them (version 0.1)

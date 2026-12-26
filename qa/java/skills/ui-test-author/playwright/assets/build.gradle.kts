plugins {
    java
    id("io.qameta.allure") version "4.3.0"
}

repositories {
    mavenCentral()
}

java {
    toolchain {
        languageVersion.set(JavaLanguageVersion.of(21))
    }
}

dependencies {
    testImplementation("com.microsoft.playwright:playwright:1.63.0")
    testImplementation("org.testng:testng:7.12.0")
    testImplementation("io.qameta.allure:allure-testng:3.0.0")
    testImplementation("com.fasterxml.jackson.core:jackson-databind:2.22.4")
    testImplementation("com.fasterxml.jackson.datatype:jackson-datatype-jsr310:2.22.4")
}

allure {
    version.set("2.46.1")
    adapter {
        allureJavaVersion.set("3.0.0")
    }
}

val tiersLeftOut = mapOf(
    "smoke" to listOf("critical", "regression"),
    "critical" to listOf("regression"),
    "regression" to emptyList(),
)
val tier = providers.gradleProperty("tier").getOrElse("regression")

tasks.test {
    useTestNG {
        suites("testng.xml")
        excludeGroups("flaky", *tiersLeftOut.getValue(tier).toTypedArray())
    }
    outputs.upToDateWhen { false }
    environment("PLAYWRIGHT_JAVA_SRC", "src/test/java")
}

tasks.register<JavaExec>("installPlaywrightBrowsers") {
    classpath = sourceSets["test"].runtimeClasspath
    mainClass.set("com.microsoft.playwright.CLI")
    args("install", "--with-deps", "chromium")
}

tasks.register<JavaExec>("playwright") {
    classpath = sourceSets["test"].runtimeClasspath
    mainClass.set("com.microsoft.playwright.CLI")
}

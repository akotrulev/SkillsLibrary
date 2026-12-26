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
    testImplementation("io.rest-assured:rest-assured:6.3.0")
    testImplementation("com.fasterxml.jackson.core:jackson-databind:2.22.4")
    testImplementation("com.fasterxml.jackson.datatype:jackson-datatype-jsr310:2.22.4")
    testImplementation("org.testng:testng:7.12.0")
    testImplementation("io.qameta.allure:allure-testng:3.0.0")
    testImplementation("io.qameta.allure:allure-rest-assured:3.0.0")

    testImplementation(platform("io.cucumber:cucumber-bom:7.34.4"))
    testImplementation("io.cucumber:cucumber-java")
    testImplementation("io.cucumber:cucumber-junit-platform-engine")
    testImplementation("io.cucumber:cucumber-picocontainer")
    testImplementation(platform("org.junit:junit-bom:5.14.2"))
    testImplementation("org.junit.jupiter:junit-jupiter-api")
    testImplementation("org.junit.platform:junit-platform-suite")
    testRuntimeOnly("org.junit.platform:junit-platform-launcher")
    testImplementation("io.qameta.allure:allure-cucumber7-jvm:3.0.0")

    testImplementation("org.springframework:spring-jdbc:7.1.1")
    testImplementation("org.postgresql:postgresql:42.7.15")
}

allure {
    version.set("2.46.1")
    adapter {
        allureJavaVersion.set("3.0.0")
    }
}

tasks.withType<Test>().configureEach {
    testClassesDirs = sourceSets.test.get().output.classesDirs
    classpath = sourceSets.test.get().runtimeClasspath
    outputs.upToDateWhen { false }
}

tasks.test {
    useTestNG {
        suites("testng.xml")
        excludeGroups("database")
    }
}

tasks.register<Test>("databaseTest") {
    useTestNG {
        suites("testng.xml")
        includeGroups("database")
    }
}

tasks.register<Test>("cucumberTest") {
    useJUnitPlatform()
    filter {
        includeTestsMatching("com.example.apitests.RunCucumberTest")
    }
}

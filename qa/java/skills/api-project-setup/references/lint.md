# Checkstyle for a Java test suite

How the rows of `## Enforced by the build` in `qa-java-lint.md` are wired. Module ids are from the Checkstyle documentation; the config below was run with Checkstyle 14.5.0 on 2026-12-26 against a class that breaks every row and a clean one. The same day `checkstyleTest` ran in both scaffolds under Gradle 9.6: clean as generated, and red with six of the seven ids on a planted class (`NoDependsOnMethods` was not planted).

## Gradle

```kotlin
plugins {
    checkstyle
}

checkstyle {
    toolVersion = "14.5.0"
}

tasks.checkstyleTest {
    exclude("gen/**")
}
```

- The plugin reads `config/checkstyle/checkstyle.xml` and runs it over the test sources as `checkstyleTest`, part of `check`. Checkstyle 14 needs JDK 21.
- Checkstyle lints every directory the source set names, generated sources included: a generated client added with `srcDir` reported `NoSleep` and `IllegalCatch`. The `exclude` takes the generated package's path inside the source directory; leave it out when nothing is generated.
- The config belongs to the test-automation module. A module that holds production code and be-java's unit tests keeps its own config, because those tests use another assertion library.

## The config

`config/checkstyle/checkstyle.xml`:

```xml
<?xml version="1.0"?>
<!DOCTYPE module PUBLIC "-//Checkstyle//DTD Checkstyle Configuration 1.3//EN" "https://checkstyle.org/dtds/configuration_1_3.dtd">
<module name="Checker">
  <property name="severity" value="error"/>
  <module name="SuppressWarningsFilter"/>
  <module name="TreeWalker">
    <module name="SuppressWarningsHolder"/>
    <module name="SuppressionXpathSingleFilter">
      <property name="id" value="TestBodyLinear"/>
      <property name="query" value="//*[not(ancestor-or-self::METHOD_DEF/MODIFIERS/ANNOTATION/IDENT[@text='Test'])]"/>
    </module>
    <module name="SuppressionXpathSingleFilter">
      <property name="id" value="TestHasNoTry"/>
      <property name="query" value="//*[not(ancestor-or-self::METHOD_DEF/MODIFIERS/ANNOTATION/IDENT[@text=('Test','BeforeMethod','AfterMethod','BeforeClass','AfterClass','BeforeSuite','AfterSuite','BeforeTest','AfterTest')])]"/>
    </module>
    <module name="IllegalToken">
      <property name="id" value="TestBodyLinear"/>
      <property name="tokens" value="LITERAL_IF, LITERAL_ELSE, LITERAL_SWITCH, QUESTION, LITERAL_FOR, LITERAL_WHILE, LITERAL_DO"/>
    </module>
    <module name="IllegalToken">
      <property name="id" value="TestHasNoTry"/>
      <property name="tokens" value="LITERAL_TRY"/>
    </module>
    <module name="EmptyCatchBlock">
      <property name="commentFormat" value="^$"/>
    </module>
    <module name="IllegalCatch"/>
    <module name="IllegalImport">
      <property name="id" value="NoAssertJ"/>
      <property name="illegalPkgs" value="org.assertj"/>
    </module>
    <module name="RegexpSinglelineJava">
      <property name="id" value="NoSleep"/>
      <property name="format" value="\bThread\.sleep\s*\(|\bTimeUnit\.\w+\.sleep\s*\(|\.waitForTimeout\s*\("/>
      <property name="ignoreComments" value="true"/>
      <property name="message" value="Wait on a condition, never sleep"/>
    </module>
    <module name="RegexpSinglelineJava">
      <property name="id" value="NoDependsOnMethods"/>
      <property name="format" value="\bdependsOnMethods\b"/>
      <property name="ignoreComments" value="true"/>
      <property name="message" value="A test runs alone and in any order"/>
    </module>
    <module name="RegexpSinglelineJava">
      <property name="id" value="ConfigAlwaysRun"/>
      <property name="format" value="@(Before|After)(Method|Class|Suite|Test|Groups)\b(?!\s*\(.*\balwaysRun\s*=\s*true)"/>
      <property name="ignoreComments" value="true"/>
      <property name="message" value="A TestNG configuration method is alwaysRun = true"/>
    </module>
  </module>
</module>
```

## How each row behaves

- **`TestBodyLinear`, `TestHasNoTry`.** `IllegalToken` flags every method, so each row carries a `SuppressionXpathSingleFilter` that keeps its violations only inside a method annotated `@Test` (`TestBodyLinear`), or `@Test` and the TestNG configuration annotations (`TestHasNoTry`). A page object, client, driver factory or teardown registry branches and loops as the house rules allow. A configuration method may branch and may not `try`. The query matches the annotation's simple name. `IllegalToken` has no message property, so a violation reads `Using 'if' is not allowed.` with the row's id in brackets.
- **`NoAssertJ`.** `IllegalImport` reports static and plain imports from `org.assertj`. Playwright's `PlaywrightAssertions.assertThat` is another package and passes. A fully qualified `org.assertj…` call with no import is missed.
- **`NoSleep`, `NoDependsOnMethods`, `ConfigAlwaysRun`.** `RegexpSinglelineJava` matches one line at a time, with comments skipped. `NoSleep` misses a statically imported `sleep(…)`. `ConfigAlwaysRun` reads the annotation's own line, so `alwaysRun = true` on the next line is a false positive: write the annotation on one line.
- **`IllegalCatch`.** It rejects `Exception`, `Throwable`, `RuntimeException` and `Error`, by simple or full name. A base class, driver factory or teardown registry that must catch broadly carries `@SuppressWarnings("checkstyle:IllegalCatch")`, which needs the `SuppressWarningsFilter` and `SuppressWarningsHolder` modules above.

## Rules with no row

One expected condition per assertion, intent-named page objects, static mutable state and `enabled = false` without a ticket have no stock check: a review finds them.

Error Prone gets no row. Its `EmptyCatch` passes a block that holds only a comment, so it sees less than `EmptyCatchBlock`, and `CatchFail` did not fire on TestNG's `Assert.fail` (both seen with Error Prone 2.53 on 2026-11-21).

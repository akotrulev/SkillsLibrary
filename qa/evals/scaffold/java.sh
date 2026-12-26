#!/usr/bin/env bash
source "$(dirname "${BASH_SOURCE[0]}")/common.sh"

create_java_suite() {
  local setup="$LIBRARY/qa/java/skills/api-project-setup"
  local shapes="$LIBRARY/qa/java/skills/test-shapes/assets/src/test/java/com/example/apitests"
  local trace="$LIBRARY/qa/java/skills/api-client-writer/references/trace-context.md"
  local links="$LIBRARY/qa/reporting/java/skills/test-reports/references/trace-links.md"
  local suite="tests/api-tests"
  local code="$suite/src/test/java/com/example/apitests"

  mkdir -p "$suite"/{config/checkstyle,src/test/resources} "$code"/{support,clients,models,tests}
  cp "$setup/assets/"{settings.gradle.kts,testng.xml,README.md} "$suite/"
  sed 's/^    java$/&\
    checkstyle/' "$setup/assets/build.gradle.kts" > "$suite/build.gradle.kts"
  printf '\ncheckstyle {\n    toolVersion = "14.5.0"\n}\n' >> "$suite/build.gradle.kts"
  fence "$setup/references/lint.md" '<module name="Checker">' > "$suite/config/checkstyle/checkstyle.xml"
  cp "$setup/assets/"{env.properties,allure.properties} "$suite/src/test/resources/"
  cp "$setup/assets/"{Env,BaseApiTest}.java "$shapes/support/TeardownRegistry.java" "$code/support/"
  cp "$setup/assets/BaseApiClient.java" "$shapes/clients/TokenProvider.java" "$code/clients/"
  cp "$shapes/models/"{ErrorDto,TokenDto}.java "$code/models/"
  fence "$trace" 'class TestTrace' | sed 's/com\.{org}/com.example/' > "$code/support/TestTrace.java"
  fence "$trace" 'class TraceparentFilter' | sed 's/com\.{org}/com.example/' > "$code/clients/TraceparentFilter.java"
  fence "$links" 'class TelemetryLinks' | sed 's/com\.{org}/com.example/' > "$code/support/TelemetryLinks.java"
}

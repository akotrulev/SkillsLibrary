---
name: conventions-review
description: Use when reviewing a Swift, SwiftUI or UIKit diff against plugin conventions. Triggers "review this PR". Not for a whole-repo audit (standards-audit).
disable-model-invocation: true
---

# iOS — Code Review

A **hostile review of one diff** against the mobile-ios rule files. It reads code: it does not build, launch or screenshot the app. Findings go in the standard severity table; the review **does not rewrite** — it points, and the `mobile-ios` agent (or the author) fixes. A whole-repo sweep with a saved report is [`standards-audit`](../standards-audit/SKILL.md).

## The checklist is the rule files

Every check, and the severity it reports, lives in one place: the mobile-ios rule files — `swift.md` (core), `swiftui.md`, `ios-accessibility.md`, `ios-styling.md`, `ios-localization.md`, `uikit.md`, `swift-networking.md`, `swift-persistence.md`, `swift-tests.md` and `xcode-config.md`.

1. **The project's copies first**: `.claude/rules/mobile-ios/` at the project root. The team may have edited them, and its edits win.
2. **Otherwise the plugin's copies**: `mobile/ios/skills/rules/` (under `${CLAUDE_PLUGIN_ROOT}` in an installed plugin). Say in the report that the project has no installed rules and that `/mobile-ios:rules` installs them.

Read `swift.md`, plus each other file whose `paths:` match a file under review, in full before the first finding. A view in a folder no glob covers still gets `swiftui.md`, `ios-accessibility.md`, `ios-styling.md` and `ios-localization.md`; judge by what the file is, not by whether its path matched. A rule loaded on its own by the session is not enough: a review needs every file that applies, not just the ones the session happened to open. Never review from memory of the rules, and never add a check the files do not contain; propose it as a rule change instead.

## Version lane

Detect before flagging: Xcode and Swift (`xcodebuild -version`, `swift-tools-version`), `SWIFT_VERSION` and default isolation **per target**, the deployment target, SwiftUI vs UIKit for the files in the diff, SwiftData / Core Data / GRDB, SPM vs CocoaPods vs Tuist. The rule files' "the codebase wins" line applies: a convention the project follows consistently is not a finding.

| Lane | Review consequence |
|---|---|
| **Xcode 27 · Swift 6 · iOS 17** | The rules as written |
| Swift 5-mode module | Swift 6 concurrency rules are advice for the module's own migration run, not findings on a feature diff; a *new* module in Swift 5 mode is a finding |
| iOS 16 target | `@Observable`, SwiftData and `@Bindable` are findings only when the diff adds them without an `#available` gate; `ObservableObject` is correct |
| UIKit file | `uikit.md` applies; a SwiftUI rule is not flagged on a UIKit screen, and a UIKit codebase is not asked to convert |
| Below iOS 16 | One finding plus a [`migration`](../migration/SKILL.md) run |

`@Observable` on iOS 16, `Observations` below iOS 26, and a Swift 6.4-only construct on a 6.2 toolchain are **findings**; a `PreviewProvider` in new code is a minor.

## Inputs needed

1. **The diff** (files or `git diff` range) and the screens it touches
2. **Lane facts** above, from the project and the module's settings

## Procedure

1. **Read the rule files** that apply (above), then each changed file end to end. Over a large diff, the *Find it with* recipes in [`conformance-checklist.md`](../standards-audit/references/conformance-checklist.md) are useful search leads; its rows are not extra checks.
2. **Walk the rules in this order**: safety and concurrency (`swift.md`), secrets, TLS and link validation, persistence migrations, then the rest. Most blockers live there.
3. **Read the code at every hit.** A grep hit is a lead, not a finding. Load the owning feature skill when a rule's application is ambiguous.
4. **Per finding**: file and line, the rule broken, a one-sentence fix. The severity is the tag on the rule, never a new judgment. One row per defect family with a count, not per site.
5. **Do not rewrite.** Hand off (below).

## Output format

```
| Severity | Location | Issue | Suggested fix |
|----------|----------|-------|---------------|
| blocker  | Sources/Profile/ProfileView.swift:41 | `user.avatarURL!` force unwrap on a server value — crashes on a missing avatar | Optional-bind or show the placeholder per `basics` |
| major    | Sources/Orders/OrdersClient.swift:18 | `URLSession.shared` with no timeout budget | Per-endpoint-class timeouts per `networking` |
```

Close with the lane line (`Xcode 27 · Swift 6 mode · iOS 17 · SwiftUI · SPM`), the finding counts by severity, and one line: `Rules: project .claude/rules/mobile-ios/ | plugin copy (not installed)`.

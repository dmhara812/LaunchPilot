# Changelog

All notable changes to LaunchPilot will be documented in this file.

This project follows Semantic Versioning.

## [Unreleased]

### Added

- Initial monorepo structure.
- .NET 10 solution and project configuration.
- Core, Windows and Desktop projects.
- WPF desktop application foundation.
- Initial xUnit test projects.
- Centralized build and NuGet package configuration.
- English and Brazilian Portuguese documentation.
- Apache License 2.0.
- Workspace profiles and application launch configuration models.
- Window placement and missing display behavior models.
- Workspace profile validation and unit tests.
- Display detection, process launching and window management contracts.
- Runtime process identity and operation result models.
- Windows display enumeration with virtual desktop geometry and work areas.
- Best-effort device-derived display identities and friendly names.
- Logical mirrored display grouping and transient identity classification.
- Display detection integration tests and native structure layout checks.
- Windows executable launching with explicit argument and working directory handling.
- Runtime process identity capture using process ID and UTC start time.
- Process launch validation, cancellation handling and integration tests with a dedicated process probe.
- Windows top-level window discovery with process identity verification.
- Conservative window candidate filtering, bounded lookup and cancellation.
- Integration tests for delayed, multiple and auxiliary windows using a dedicated WPF probe.
- Windows window placement in normal and maximized modes.
- Working-area-relative custom bounds and per-monitor DPI handling.
- Window identity and monitor validation with native placement readback.
- Multi-monitor window placement integration tests using the WPF probe.
- Sequential workspace profile execution with per-application launch delays.
- Display fallback policies and individual application execution results.
- Cancellation-aware workspace execution and protection against overlapping runs.
- End-to-end workspace execution tests with process and window probes.
- JSON v1 workspace profile persistence with per-user storage.
- Explicit profile creation, retrieval, update, deletion and catalog diagnostics.
- Validated workspace profile import and export with conflict protection.
- Temporary-file writes and explicit replacement of existing profile documents.
- Automated profile persistence and JSON validation tests.
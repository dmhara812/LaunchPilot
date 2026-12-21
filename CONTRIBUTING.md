# Contributing to LaunchPilot

Thank you for your interest in contributing to LaunchPilot.

## Development Guidelines

- Keep source code, comments and commit messages in English.
- Follow the existing project architecture.
- Keep business logic independent of the desktop interface.
- Add automated tests whenever applicable.
- Avoid unnecessary dependencies.
- Never commit credentials, secrets or personal data.
- Update documentation when changing application behavior.

## Branch Naming

Use descriptive branch names:

- `feature/monitor-detection`
- `fix/window-positioning`
- `docs/update-readme`
- `refactor/orchestration-service`

## Commit Messages

Follow the Conventional Commits convention.

Examples:

- `feat: implement monitor detection`
- `fix: handle disconnected displays`
- `test: add orchestration tests`
- `docs: update project documentation`
- `chore: update build configuration`

## Validation

Before submitting changes, run:

```shell
dotnet build LaunchPilot.sln
dotnet test LaunchPilot.sln
```

Ensure the solution builds successfully and all applicable tests pass.

## Pull Requests

Describe the proposed changes, their motivation and the validation performed.

Keep pull requests focused on a single feature, fix or improvement.
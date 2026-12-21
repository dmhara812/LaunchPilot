# LaunchPilot

**English** | [Português (Brasil)](README.pt-BR.md)

LaunchPilot is an open-source Windows desktop application designed to automate application startup, manage multi-monitor environments, and orchestrate personalized workspaces.

Its goal is to simplify repetitive desktop setup tasks through configurable automation profiles.

> **Project status:** Early development. No stable release is available yet.

## Planned Features

- Automated application startup after Windows sign-in.
- Multi-monitor detection and management.
- Automatic window positioning and resizing.
- Configurable application startup sequences and delays.
- Application and browser launching.
- Custom workspace profiles.
- Background execution with system tray integration.
- Configuration import and export.
- Support for disconnected displays.
- English and Brazilian Portuguese localization.

## Technology Stack

- C# and .NET 10
- WPF and MVVM
- Windows API
- JSON
- xUnit
- Inno Setup

## Project Architecture

| Project | Responsibility |
| --- | --- |
| LaunchPilot.Core | Business rules, models and orchestration contracts |
| LaunchPilot.Windows | Windows integration and infrastructure |
| LaunchPilot.Desktop | Desktop user interface and application hosting |
| LaunchPilot.Core.Tests | Core unit tests |
| LaunchPilot.Windows.Tests | Windows integration tests |

All components are maintained within a single repository.

## Getting Started

### Prerequisites

- Windows
- .NET 10 SDK
- Git

### Clone the repository

```shell
git clone https://github.com/dmhara812/LaunchPilot.git
cd LaunchPilot
```

### Build

```shell
dotnet restore LaunchPilot.sln
dotnet build LaunchPilot.sln
```

### Run

```shell
dotnet run --project src/LaunchPilot.Desktop
```

### Run tests

```shell
dotnet test LaunchPilot.sln
```

## Roadmap

- [ ] Application orchestration engine
- [x] Monitor detection and identification
- [ ] Process and window management
- [ ] Workspace profile management
- [ ] Desktop configuration interface
- [ ] Background execution
- [ ] Windows startup integration
- [ ] Localization
- [ ] Windows installer
- [ ] Automated builds and releases

## Contributing

Contributions, suggestions and bug reports are welcome.

Please read the [contribution guidelines](CONTRIBUTING.md) before submitting changes.

## License

LaunchPilot is licensed under the [Apache License 2.0](LICENSE).

## Author

Developed by [Daniel Massataka Hara](https://github.com/dmhara812).
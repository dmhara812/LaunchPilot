# LaunchPilot

[English](README.md) | **Português (Brasil)**

O LaunchPilot é uma aplicação desktop de código aberto para Windows, desenvolvida para automatizar a inicialização de aplicativos, gerenciar ambientes com múltiplos monitores e orquestrar espaços de trabalho personalizados.

Seu objetivo é simplificar tarefas repetitivas de configuração do ambiente de trabalho por meio de perfis de automação configuráveis.

> **Status do projeto:** Em desenvolvimento inicial. Ainda não existe uma versão estável disponível.

## Funcionalidades planejadas

- Inicialização automática de aplicativos após o login no Windows.
- Detecção e gerenciamento de múltiplos monitores.
- Posicionamento e redimensionamento automático de janelas.
- Configuração da sequência e dos intervalos de inicialização.
- Inicialização de aplicativos e navegadores.
- Perfis personalizados de ambientes de trabalho.
- Execução em segundo plano com integração à bandeja do sistema.
- Importação e exportação de configurações.
- Tratamento de monitores desconectados.
- Disponibilidade em inglês e português brasileiro.

## Tecnologias

- C# e .NET 10
- WPF e MVVM
- Windows API
- JSON
- xUnit
- Inno Setup

## Arquitetura do projeto

| Projeto | Responsabilidade |
| --- | --- |
| LaunchPilot.Core | Regras de negócio, modelos e contratos de orquestração |
| LaunchPilot.Windows | Integração com Windows e infraestrutura |
| LaunchPilot.Desktop | Interface desktop e hospedagem da aplicação |
| LaunchPilot.Core.Tests | Testes unitários do Core |
| LaunchPilot.Windows.Tests | Testes de integração com Windows |

Todos os componentes são mantidos em um único repositório.

## Primeiros passos

### Pré-requisitos

- Windows
- SDK do .NET 10
- Git

### Clonar o repositório

```shell
git clone https://github.com/dmhara812/LaunchPilot.git
cd LaunchPilot
```

### Compilar

```shell
dotnet restore LaunchPilot.sln
dotnet build LaunchPilot.sln
```

### Executar

```shell
dotnet run --project src/LaunchPilot.Desktop
```

### Executar os testes

```shell
dotnet test LaunchPilot.sln
```

## Roadmap

- [ ] Motor de orquestração de aplicativos
- [x] Detecção e identificação de monitores
- [ ] Gerenciamento de processos e janelas
- [ ] Gerenciamento de perfis
- [ ] Interface desktop de configuração
- [ ] Execução em segundo plano
- [ ] Integração com a inicialização do Windows
- [ ] Internacionalização
- [ ] Instalador Windows
- [ ] Builds e releases automatizados

## Contribuições

Contribuições, sugestões e relatos de problemas são bem-vindos.

Consulte as [diretrizes de contribuição](CONTRIBUTING.md) antes de enviar alterações.

## Licença

O LaunchPilot é disponibilizado sob a [Apache License 2.0](LICENSE).

## Autor

Desenvolvido por [Daniel Massataka Hara](https://github.com/dmhara812).
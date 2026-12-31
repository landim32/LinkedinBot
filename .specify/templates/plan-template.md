# Implementation Plan: [FEATURE]

**Branch**: `[###-feature-name]` | **Date**: [DATE] | **Spec**: [link]
**Input**: Feature specification from `/specs/[###-feature-name]/spec.md`

**Note**: This template is filled in by the `/speckit.plan` command. See `.specify/templates/plan-template.md` for the execution workflow.

## Summary

[Extract from feature spec: primary requirement + technical approach from research]

## Technical Context

<!--
  ACTION REQUIRED: Replace the content in this section with the technical details
  for the project. The structure here is presented in advisory capacity to guide
  the iteration process.
-->

**Language/Version**: [e.g., Python 3.11, Swift 5.9, Rust 1.75 or NEEDS CLARIFICATION]  
**Primary Dependencies**: [e.g., FastAPI, UIKit, LLVM or NEEDS CLARIFICATION]  
**Storage**: [if applicable, e.g., PostgreSQL, CoreData, files or N/A]  
**Testing**: [e.g., pytest, XCTest, cargo test or NEEDS CLARIFICATION]  
**Target Platform**: [e.g., Linux server, iOS 15+, WASM or NEEDS CLARIFICATION]
**Project Type**: [e.g., library/cli/web-service/mobile-app/compiler/desktop-app or NEEDS CLARIFICATION]  
**Performance Goals**: [domain-specific, e.g., 1000 req/s, 10k lines/sec, 60 fps or NEEDS CLARIFICATION]  
**Constraints**: [domain-specific, e.g., <200ms p95, <100MB memory, offline-capable or NEEDS CLARIFICATION]  
**Scale/Scope**: [domain-specific, e.g., 10k users, 1M LOC, 50 screens or NEEDS CLARIFICATION]

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Derived from `.specify/memory/constitution.md` v3.1.0. Mark each gate PASS / FAIL / N/A with a
one-line justification. Any FAIL must be recorded in Complexity Tracking below or the plan is blocked.

- [ ] **I. Camadas** — Todo arquivo novo/alterado está na camada dona da responsabilidade, sem
      referência que viole `Console/Worker → Application → Infra* → Infra.Interfaces → Domain → DTO`
      ou `Api/CloudWorker → Application → Infra.Saas → Domain.Saas → Infra.Interfaces → DTO`?
      `DTO` sem nenhuma dependência de projeto ou pacote? Bot local sem referência ao SaaS?
- [ ] **II. Composição** — Cada abstração nova pertence à camada que a consome e todo serviço é
      registrado só em `LinkedinBot.Application` (`Initializer.cs` / `SaasInitializer.cs`), com
      lifetime explícito (Scoped para repositórios com `DbContext`)?
- [ ] **III. Configuração** — Toda configuração nova é tipada via `IOptions<T>` em `DTO`, está na
      seção correta, foi espelhada no `.example` e não traz secrets?
- [ ] **IV. Integração LinkedIn** — Seletores novos em `Infra/Constants/Selectors.cs`
      (`Selectors.ExternalForm` para sites de empregadores)? O fluxo degrada em vez de quebrar?
      Candidaturas externas continuam sem envio automático?
- [ ] **V. Observabilidade** — Níveis Serilog corretos e nenhum segredo, token, cookie ou currículo
      em log?
- [ ] **VI. Extensão** — Mudança em `extension/` usa só a API HTTP, com permissões mínimas justificadas,
      sem código remoto, sem regra de negócio duplicada, com token e senha protegidos e sem enviar
      candidaturas?
- [ ] **Skills** — `dotnet-architecture` para entidades novas; `dotnet-auth` para autenticação;
      `react-architecture` se a interface da extensão usar React?
- [ ] **Isolamento e erros** — Toda entidade de usuário tem `user_id` + filtro global e o usuário vem
      só da claim/contexto do job? Erros de negócio via `AppException`, e 500 genérico sem `ex.Message`?
- [ ] **Banco** — Tabelas/colunas novas em snake_case, PK bigint `{entidade}_id`, sem Cascade, e
      migration para todo provider EF afetado?
- [ ] **Testes** — Mudança no SaaS tem testes do `qa-developer` (`LinkedinBot.Tests` /
      `LinkedinBot.ApiTests`)? Mudança no bot local foi exercitada numa execução real do host?
      Mudança na extensão tem testes em `extension/` e foi exercitada no Chrome?
- [ ] **Docs** — `CLAUDE.md` atualizado se arquitetura, configuração, DI ou comandos mudaram?

## Project Structure

### Documentation (this feature)

```text
specs/[###-feature]/
├── plan.md              # This file (/speckit.plan command output)
├── research.md          # Phase 0 output (/speckit.plan command)
├── data-model.md        # Phase 1 output (/speckit.plan command)
├── quickstart.md        # Phase 1 output (/speckit.plan command)
├── contracts/           # Phase 1 output (/speckit.plan command)
└── tasks.md             # Phase 2 output (/speckit.tasks command - NOT created by /speckit.plan)
```

### Source Code (repository root)
<!--
  ACTION REQUIRED: Replace the placeholder tree below with the concrete layout
  for this feature. Delete unused options and expand the chosen structure with
  real paths (e.g., apps/admin, packages/something). The delivered plan must
  not include Option labels.
-->

```text
# [REMOVE IF UNUSED] Option 1: Single project (DEFAULT)
src/
├── models/
├── services/
├── cli/
└── lib/

tests/
├── contract/
├── integration/
└── unit/

# [REMOVE IF UNUSED] Option 2: Web application (when "frontend" + "backend" detected)
backend/
├── src/
│   ├── models/
│   ├── services/
│   └── api/
└── tests/

frontend/
├── src/
│   ├── components/
│   ├── pages/
│   └── services/
└── tests/

# [REMOVE IF UNUSED] Option 3: Mobile + API (when "iOS/Android" detected)
api/
└── [same as backend above]

ios/ or android/
└── [platform-specific structure: feature modules, UI flows, platform tests]
```

**Structure Decision**: [Document the selected structure and reference the real
directories captured above]

## Complexity Tracking

> **Fill ONLY if Constitution Check has violations that must be justified**

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| [e.g., 4th project] | [current need] | [why 3 projects insufficient] |
| [e.g., Repository pattern] | [specific problem] | [why direct DB access insufficient] |

# Agents

Specialized agent definitions with scoped responsibilities
(per constitution Principle II).

- **Language**: English only.
- **Authoring**: Claude Code flat-file convention — each agent is a single
  Markdown file at `agents/<agent-name>.md` (kebab-case). Mandatory YAML
  frontmatter fields: `name`, `description`, `tools`. `model` is optional.
  Body states role, composed skills (by reference), and boundaries
  (out-of-scope deferral behavior).

Authoritative sources:
- [.specify/memory/constitution.md](../.specify/memory/constitution.md)
- [specs/001-repo-restructure-agents/contracts/agent-schema.md](../specs/001-repo-restructure-agents/contracts/agent-schema.md)

## LinkedinBot

These definitions come from `awesome-ai-skills` and were adjusted where they
conflicted with the LinkedinBot constitution
([.specify/memory/constitution.md](../../.specify/memory/constitution.md)),
which prevails. The project has a .NET backend and a Chrome extension
(`extension/`), so only these agents apply: `analyst`, `dotnet-developer`,
`qa-developer`, `react-developer` (extension only) and `devops-engineer`
(see "Responsabilidades dos Agentes"). The others (`dotnet-mobile-developer`, `ux-designer`, `social-media`,
`music-compositor`) are kept only for parity with `awesome-ai-skills` and
must not be used here.

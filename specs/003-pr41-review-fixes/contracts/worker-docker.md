# Contract: Worker no Docker (compose + .env)

Interface exposta a quem roda o bot: o que `docker compose up` entrega sem arquivos extras e o que pode
ser mudado pelo `.env` ou pelo override.

## Sem `.env` e sem override

- Worker sobe com Firefox headless, perfil em `/app/user-data/firefox` (volume `worker-userdata`).
- Quando o LinkedIn pede o código por e-mail, o Worker loga em `Warning` como digitar e espera até 15 min:
  `docker attach linkedinbot-worker`, digitar só o código; sair com Ctrl+P, Ctrl+Q.
- Screenshots de diagnóstico do login aparecem em `./docker-debug/` no computador de quem roda.
- Login com falha: o Worker pausa e loga onde estão os screenshots e como retomar
  (`docker compose restart worker`).

## `.env` (opcional; modelo em `.env.example`)

| Variável | Padrão | Efeito |
|---|---|---|
| `BROWSER_ENGINE` | `firefox` | `chromium` volta ao navegador antigo (usa `Browser__Channel`) |
| `BROWSER_USER_DATA_DIR` | `/app/user-data/firefox` | pasta do perfil; uma por engine |
| `LINKEDIN_VERIFICATION_CODE_FROM_CONSOLE` | `true` | `false` espera 120 s pela verificação na janela do navegador |

## `docker-compose.override.yml` (opcional, ignorado pelo Git)

Só caminhos pessoais. Quando monta configuração e currículo, usa os mesmos caminhos do compose:

```yaml
services:
  worker:
    volumes:
      - ./LinkedinBot.Worker/appsettings.json:/app/appsettings.json:ro
      - ./LinkedinBot.Worker/resume.md:/app/resume.md:ro
      - /caminho/pessoal/curriculo.pdf:/app/curriculo.pdf:ro
    environment:
      Resume__PdfPath: /app/curriculo.pdf
```

O exemplo usa formato de mapa em `environment`, como a skill `docker-compose-config` pede (item 6).

## Logs (Princípio V)

- Endereços de página aparecem sem query string e sem fragmento (ex.:
  `https://www.linkedin.com/checkpoint/challenge/`), no log do screenshot e na exceção depois do código.

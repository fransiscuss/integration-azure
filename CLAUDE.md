# integration-azure

Reusable, config-driven Azure Function connectors (.NET 10, isolated worker). See
`docs/ARCHITECTURE.md` for the full design and `docs/CONNECTOR-CATALOG.md` for what each
connector under `functions/` does.

Each connector is an independently deployable microservice: one folder, one build artifact,
zero integration-specific code. Integrations are composed by adding a YAML file under
`integrations/` — never by copying or branching connector code. See
`docs/AUTHORING-A-CONNECTOR.md` before adding a new connector.

## Git conventions

- Claude MUST NOT run `git commit`, `git push`, `gh pr create`, or any other history-writing
  git command. Stage nothing. Write files only; the repository owner commits.
- If asked to prepare a commit, output the suggested message as text for review — do not execute it.
- Commits are authored by the repository owner: fsetiawan. Never set a different author or committer.
- NEVER add `Co-Authored-By: Claude …`, `🤖 Generated with Claude Code`, or any other AI attribution
  trailer, footer, or marker to a commit message, PR body, issue, or code comment.
- Commit messages read as ordinary human commits:
  - imperative subject, ≤ 72 chars, no trailing period, no emoji
  - body only when the *why* isn't obvious from the diff; wrap at 72
  - no conventional-commit prefixes, no ticket-bot boilerplate, no changelog templates
  - plain and specific: "add blob lease around sftp poll", "fix off-by-one in page cursor"
  - avoid AI-tell vocabulary: "comprehensive", "robust", "seamlessly", "leverage", "enhance"
- Code comments follow the same rule: sparse, explaining *why*, matching surrounding density.
  No section-banner comments, no restating the code, no "Step 1 / Step 2" narration.
- Documentation is written plainly. No marketing adjectives, no emoji headers.

## Toolchain

Building this repo requires the **.NET 10 SDK** (`global.json` pins it). Azure Functions Core
Tools v4 is needed to run a connector locally (`func start`); Terraform ≥ 1.9 for `infra/`;
Docker for the Testcontainers-based integration tests. See `README.md` for install commands.

## Layout

- `shared/` — libraries consumed by every connector via `ProjectReference`. No NuGet feed;
  this is the only form of code reuse across connectors.
- `functions/<name>/` — one connector per folder. Each has its own `README.md`,
  `connector.yaml` manifest, config schema, Terraform module under `infra/`, and tests.
- `integrations/*.yaml` — composes connector instances into a running integration.
- `infra/terraform/` — the platform module plus the generic per-connector deployment module
  and the composition layer that reads `integrations/*.yaml`.

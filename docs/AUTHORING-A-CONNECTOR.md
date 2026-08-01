# Authoring a connector

A connector is a self-contained Azure Function: one job, one folder, no integration-specific
code. This is how to add one.

## 1. Copy the shape, not the code

Every connector folder has the same anatomy. The easiest starting point is
`scripts/new-connector.sh <name>`, which creates the skeleton below from the closest existing
connector with a similar trigger type. Fill in the logic afterwards.

```
functions/<name>/
├─ README.md                        # required — see template below
├─ connector.yaml                   # required — machine-readable manifest
├─ <Name>.csproj                    # ProjectReference → shared/* only, no NuGet
├─ Program.cs                       # host builder, DI, options validation
├─ host.json
├─ Functions/<Name>Function.cs      # the trigger(s)
├─ Options/<Name>Options.cs         # + a FluentValidation validator
├─ config/
│  ├─ <name>.schema.json            # JSON Schema for this connector's config
│  └─ <name>.sample.yaml
├─ infra/
│  ├─ main.tf                       # only the infra THIS connector needs
│  ├─ variables.tf
│  └─ outputs.tf
└─ tests/
   └─ <Name>.Tests/
```

## 2. Write `connector.yaml` first

It is the contract. Decide the trigger, what contract it consumes and produces (usually
`PipelineEnvelope`), and what infrastructure it needs before writing any C#. See
`functions/subscription/connector.yaml` for a fully worked routing example, or any other
connector for a simpler linear one.

## 3. Write the README

The `connector-contract.yml` CI workflow checks that every `requires:` entry in
`connector.yaml` has a matching row in the README's "Infrastructure required" table, and
that every file in the anatomy above exists. A connector that doesn't document its own
infrastructure will fail the PR check. Sections, in order:

1. Purpose — one paragraph.
2. Trigger & bindings — trigger type, message contract in and out.
3. Infrastructure required — the table CI cross-checks against `connector.yaml`.
4. Configuration — every setting: name, type, required/optional, default, description.
5. Behaviour — happy path, retry semantics, what dead-letters, what silently consumes.
6. Observability — spans, metrics, log scopes.
7. Local development — how to run it alone against emulators.
8. Deploying — the Terraform snippet that instantiates it.

## 4. Reuse shared code, don't fork it

Connectors reference `shared/` projects, never copy from another connector. If two
connectors need the same behaviour, the behaviour belongs in `shared/Integration.Core` or a
new `shared/Integration.Connectors.*` project — not duplicated.

| Need | Use |
|---|---|
| Read/validate config | `Integration.Core.Configuration` (`BlobConfigurationProvider`, `IValidateOptions<T>` + FluentValidation) |
| Ledger read/write | `Integration.Core.Ledger` (`LedgerIdFactory`, `IPipelineLedger`) |
| Retry a transient call | `Integration.Core.Resilience` (Polly pipelines) |
| Dead-letter a message | `Integration.Core.Messaging.DeadLetterHelper` |
| Emit a span/metric | `Integration.Core.Telemetry` (`ActivitySource`, `Meter`) per connector |
| SFTP, PGP, zip, HTTP sinks | the matching `Integration.Connectors.*` project |
| Evaluate a config expression (`${...}`) | `Integration.Core.Expressions.IExpressionEvaluator` |

## 5. Add the integration test fixture

`tests/Integration.E2E.Tests` is where a connector proves it works against real emulators
(Azurite, the Service Bus emulator, the Cosmos emulator, `atmoz/sftp`, WireMock). Add a
fixture there once the connector's own unit tests pass.

## 6. Wire it into an integration

Adding the connector to a running pipeline is a config change, not a code change: add a
`flow:` entry in the relevant `integrations/*.yaml`, or create a new one. `terraform plan`
against `infra/terraform/envs/<env>` should show only new resources — never a diff inside
`functions/` or `shared/`.

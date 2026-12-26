# Architecture

The repository is a set of independently deployable Azure Function connectors. An
integration is a YAML composition of those connectors — adding an integration means
adding configuration, not code.

## Two entry points, one pipeline

```mermaid
flowchart LR
  subgraph Ingress
    P[publish<br/>timer · SFTP poll]
    F[facade<br/>HTTP · config routes]
  end

  subgraph Queue["Service Bus"]
    Q1[(ingress queue)]
  end

  subgraph Processing
    PRE[preprocessing<br/>PGP decrypt]
    DEC[decompress<br/>extract archive]
    SUB[subscription<br/>route by config]
    TR[transformation<br/>payload → payload]
    CMP[compress<br/>zip output]
    POST[postprocessing<br/>PGP encrypt]
  end

  subgraph Egress
    DEL[delivery<br/>SFTP · ordered]
    SEN[sender<br/>SFTP · any order]
    API[apidelivery<br/>paged REST]
    WH[webhookdelivery<br/>ordered webhook]
    SEQ[sequence<br/>ordering gate]
  end

  LED[(ledger<br/>received / ready)]

  P --> Q1
  F -->|CloudEvent| Q1
  Q1 --> PRE --> DEC --> SUB
  SUB --> TR --> CMP --> POST
  POST --> DEL
  POST --> SEN
  SUB --> API
  SUB --> WH
  SEQ -.->|gates| DEL
  Q1 -.->|state| LED
  POST -.->|state| LED
```

Each connector has exactly one job. The arrows are configuration: `subscription`
decides which connector receives an event, based on the integration YAML rather than
on code in the connector.

## Why the split

- **One job per connector.** A connector that decrypts does not also route. That keeps
  each deployable small enough to reason about during an incident.
- **Configuration over forking.** Partner differences are expressed as a route, a
  transform name and an egress choice in YAML. A new partner does not produce a new
  service.
- **Ordering is a choice, not a default.** `delivery` is strictly ordered and `sender`
  is unordered; `sequence` sits between ordered deliveries so no component has to hold
  a message lock while it waits.
- **The ledger is the record of movement.** Received and ready states are written as
  payloads move, which is what makes duplicate detection and support questions
  answerable without reading logs.
- **Crypto at the edges.** `preprocessing` decrypts inbound only when configuration
  asks for it; `postprocessing` encrypts outbound. Cleartext stays on private storage
  between those two points.

## Where to look next

| Topic | File |
|---|---|
| Adding a connector | [`AUTHORING-A-CONNECTOR.md`](AUTHORING-A-CONNECTOR.md) |
| The facade pipeline in detail | [`FACADE.md`](FACADE.md) |
| Delivery and handover context | [`HANDOFF.md`](HANDOFF.md) |
| Per-connector configuration and manifests | `functions/<connector>/README.md` |

Design rationale for a specific decision, in narrative form: the
[integration platform case study](https://fransiscuss.com/case-studies/azure-integration-platform/).

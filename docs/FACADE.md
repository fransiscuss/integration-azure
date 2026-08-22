# Facade connector

The facade connector is config-driven HTTP ingress. A single anonymous Azure Function
trigger serves every route defined in `config/routes.yaml`. For each request it matches
the path, authenticates, optionally validates the JSON body, maps the request to a
CloudEvent v1.0, and publishes it to one or more sinks. Adding an endpoint is a config
change — never a code change.

## Route matching

The HTTP trigger uses a catch-all route (`{*path}`) so Azure Functions does not have to
know the route table at compile time. The actual matching is done inside the connector
by ASP.NET Core's `TemplateMatcher`, the same engine MVC uses.

- `basePath` is prepended to every route template. With `basePath: api/v1` and a route
  `orders/{orgId:guid}/created`, a request to `POST /api/v1/orders/123e4567-e89b-12d3-a456-426614174000/created`
  matches.
- Route constraints are supported: `{orgId:guid}`, `{id:int}`, `{name:minlength(3)}`, etc.
- `methods` is a list of allowed HTTP methods; the default is `[POST]`.
- Routes are evaluated in declared order; first match wins.

If no route matches, the function returns `404`.

## Auth modes

Because the trigger itself is anonymous, auth is enforced per route by `RouteAuthenticator`.

| Mode | Behaviour |
|---|---|
| `none` | No auth check. |
| `functionKey` | Compares the `x-functions-key` header against the secret in `secretSettingName`. |
| `apiKey` | Compares the configured header (`headerName`, default `x-api-key`) against the secret in `secretSettingName`. |
| `hmac` | Computes the HMAC-SHA256 hex digest of the request body using the secret in `secretSettingName`, and compares it to the configured header (`headerName`, default `x-signature`). |
| `aadJwt` | Validates the `Authorization: Bearer ...` token as an Azure AD JWT against `issuer` and `audience`, using the OIDC discovery endpoint. `requiredScopes` are checked against the `scp` claim if provided. |

`secretSettingName` is the name of an app setting that holds the resolved secret (often a
Key Vault reference). Auth runs after body-size and content-type checks but before
validation and mapping.

## CloudEvent mapping

Each route's `cloudEvent` block defines how the inbound request becomes a CloudEvent.

### Binding

- `structured` (default): the full CloudEvent JSON envelope becomes the sink message body.
- `binary`: the CloudEvent `data` becomes the sink message body; standard attributes ride
  as broker-specific headers/properties, and extension attributes are projected onto
  `ApplicationProperties` for Service Bus sinks.

### Standard attributes

`type`, `source`, and `id` are required. `specversion` defaults to `1.0`. `time` defaults to
the current UTC timestamp if not supplied. Optional attributes are `subject`,
`datacontenttype`, and `dataschema`.

### Extension attributes

`extensions` is a map of attribute names to expressions. Extension values are strings in
structured mode and become broker headers/properties in binary mode. Extension names may
not clash with the seven standard CloudEvent attribute names.

### Expression language

Every CloudEvent attribute, extension, sink property, and response field is evaluated by
the shared expression evaluator. Templates use `${...}` interpolation; a value that is a
single `${...}` keeps its JSON type.

| Token | Meaning |
|---|---|
| `$` | The whole request body. |
| `$.field` or `$.nested.field` | JSONPath lookup in the body. |
| `$header['name']` | Request header lookup (case-insensitive). |
| `$route['name']` | Matched route value. |
| `$query['name']` | Query-string value. |
| `$env['NAME']` | Environment variable. |
| `$config.key` | Flattened connector configuration value. |
| `$ce` or `$ce.attribute` | The mapped CloudEvent envelope (available in sinks and responses). |
| `$now` | Current UTC timestamp as ISO 8601. |
| `$newGuid` | A new GUID. |
| `$traceId` / `$requestId` | W3C trace id and a per-request GUID. |

Pipes are applied left to right: `| hash:sha256`, `| substr:0,16`, `| upper`, `| lower`,
`| trim`, `| json`, `| iso8601`, `| default:'fallback'`. Alternatives use `??`:
`${$.orderId ?? $newGuid}`.

### Data passthrough

`data` defaults to `${$}`, which copies the request body unchanged. Any expression that
resolves to `null` removes the data field from the structured envelope.

## Response templating

The `response` block has five cases. Each case has `status`, `headers`, `body`, and
`problemDetails`.

| Case | When it runs | Default |
|---|---|---|
| `onSuccess` | All sinks accepted the event, or at least one accepted it with `onPartialFailure: accept`. | `202` |
| `onValidationError` | Invalid JSON, schema validation failure, or an unresolvable required CloudEvent attribute. | `400` + problem details |
| `onAuthError` | Authentication failed. | `401` + problem details |
| `onIdempotentReplay` | The `Idempotency-Key` header was already seen. | `200` |
| `onSinkError` | One or more sinks failed and the route treats that as a failure. | `503` + problem details |

`status` is the HTTP status code. `headers` is a map of header names to expression
templates. `body` is a JSON object or literal expression. When `problemDetails` is `true`,
the body is wrapped as an RFC 9457 problem-details object and the content type becomes
`application/problem+json`; the connector also fills `detail` with the error message.

The response context includes the mapped CloudEvent, so `$ce.id`, `$ce.type`, and custom
extension attributes such as `$ce.correlationid` can be returned to the caller.

## Idempotency

If `defaults.idempotency` is configured, the connector reads the configured header
(default `Idempotency-Key`) before mapping. The first time a key is seen for a route it
is recorded in Cosmos DB with the configured TTL (default 24 hours). On a replay, the
request is mapped again but not republished, and `response.onIdempotentReplay` is returned
instead.

If the header is absent, idempotency is skipped and the request is processed normally.

## Sample route configuration

See `functions/facade/config/facade.sample.yaml` for the full file. The condensed version
below shows the structure:

```yaml
basePath: api/v1

defaults:
  maxBodyBytes: 262144
  requireContentType: application/json
  idempotency:
    header: Idempotency-Key
    ttl: "24:00:00"

routes:
  - id: order-created
    route: "orders/{orgId:guid}/created"
    methods: [POST]
    auth:
      mode: aadJwt
      issuer: "https://login.microsoftonline.com/${tenantId}/v2.0"
      audience: "api://integration-facade"
      requiredScopes: [events.publish]
    validation:
      schemaRef: payloads/order-created.v1.json
      rejectUnknownProperties: true
    cloudEvent:
      binding: structured
      specversion: "1.0"
      type: "com.acme.order.created.v1"
      source: "/acme/orders/${$route['orgId']}"
      id: "${$.orderId ?? $newGuid}"
      subject: "orders/${$.customer.id}"
      time: "${$.occurredAt ?? $now}"
      datacontenttype: application/json
      extensions:
        correlationid: "${$header['x-correlation-id'] ?? $traceId}"
        tenantid: "${$.customer.tenantId}"
        partitionkey: "${$.customer.id | hash:sha256 | substr:0,16}"
        ingestedby: facade
      data: "${$}"
    sinks:
      - kind: eventgrid
        endpoint: "${$env['EVENTGRID_TOPIC_ENDPOINT']}"
      - kind: servicebus-queue
        queueOrTopic: "${$env['ORDERS_QUEUE']}"
        messageId: "${$ce.id}"
        sessionId: "${$.customer.id}"
        applicationProperties:
          ce-type: "${$ce.type}"
          ce-source: "${$ce.source}"
          tenantId: "${$.customer.tenantId}"
    onPartialFailure: fail
    response:
      onSuccess:
        status: 202
        headers:
          Location: "/api/v1/orders/${$.orderId}"
          x-correlation-id: "${$ce.correlationid}"
        body:
          status: accepted
          eventId: "${$ce.id}"
          receivedAt: "${$now}"
      onValidationError: { status: 400, problemDetails: true }
      onAuthError: { status: 401, problemDetails: true }
      onIdempotentReplay:
        status: 200
        body: { status: duplicate, eventId: "${$ce.id}" }
      onSinkError:
        status: 503
        headers: { Retry-After: "30" }
        problemDetails: true

  - id: teams-webhook-relay
    route: "webhooks/teams"
    methods: [POST]
    auth:
      mode: hmac
      secretSettingName: TEAMS_WEBHOOK_HMAC_SECRET
      headerName: x-signature
    cloudEvent:
      type: "com.acme.webhook.teams.v1"
      source: "/acme/webhooks/teams"
      id: "${$newGuid}"
      data: "${$}"
    sinks:
      - kind: servicebus-queue
        queueOrTopic: "${$env['TEAMS_RELAY_QUEUE']}"
    response:
      onSuccess: { status: 202 }
```

Sink kinds are `eventgrid`, `servicebus-queue`, and `servicebus-topic`. For Event Grid
sinks, `endpoint` is required. For Service Bus sinks, `queueOrTopic` is required;
`messageId`, `sessionId`, and `applicationProperties` are optional.

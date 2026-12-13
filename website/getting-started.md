# Getting started

## Run it

!!! info

    This stack is for trying vfps out, not for keeping data: it uses well-known database and
    object storage credentials, stores everything in anonymous volumes, and has authentication
    turned off. See [Production deployment](deployment/production.md) to run vfps for real.

With [Docker Compose](https://docs.docker.com/compose/install/) 2.34 or later, start vfps, a
PostgreSQL database and SeaweedFS as object storage straight from an OCI artifact:

<!-- x-release-please-start-version -->

```sh
docker compose -f oci://ghcr.io/miracum/vfps/compose/getting-started:v1.35.2 up
```

<!-- x-release-please-end -->

Then create a namespace and a first pseudonym through the REST API:

```sh
curl -X POST http://localhost:8080/v1/namespaces \
  -H "Content-Type: application/json" \
  -d '{"name": "test", "pseudonymGenerationMethod": "PSEUDONYM_GENERATION_METHOD_SECURE_RANDOM_BASE64URL_ENCODED", "pseudonymLength": 32}'

curl -X POST http://localhost:8080/v1/namespaces/test/pseudonyms \
  -H "Content-Type: application/json" \
  -d '{"originalValue": "to be pseudonymized"}'
```

Visit <http://localhost:8080/ui/namespaces/test/pseudonyms> to see the generated
pseudonym in the [admin UI](admin-ui.md):

![View of the test namespace](img/ui/ui-getting-started-light.png#only-light)
![View of the test namespace](img/ui/ui-getting-started-dark.png#only-dark)

The stack also creates a `demo` namespace on startup, with 16-character random hex pseudonyms, to
pseudonymize into right away. It includes object storage, so [CSV batches](batches.md) work too -
from the admin UI, or with the API example there after replacing the `development` namespace with
`demo`.

To stop the stack and delete everything it stored:

```sh
docker compose -p vfps-getting-started down --volumes
```

## Using gRPC

You can use the JSON-transcoded REST API described via OpenAPI or interact with the service using gRPC.
The server offers gRPC reflection, so a client like [grpcurl](https://github.com/fullstorydev/grpcurl)
needs no `.proto` files. To create a new namespace:

```sh
grpcurl \
  -plaintext \
  -d '{"name": "test", "pseudonymGenerationMethod": "PSEUDONYM_GENERATION_METHOD_SECURE_RANDOM_BASE64URL_ENCODED", "pseudonymLength": 32}' \
  127.0.0.1:8081 \
  vfps.api.v1.NamespaceService/Create
```

And to create a new pseudonym inside this namespace:

```sh
grpcurl \
  -plaintext \
  -d '{"namespace": "test", "originalValue": "to be pseudonymized"}' \
  127.0.0.1:8081 \
  vfps.api.v1.PseudonymService/Create
```

`grpcurl -plaintext 127.0.0.1:8081 list` lists the services, and `describe` shows their methods and
messages. See [gRPC API](grpc.md) for more, including a container image that comes with grpcurl.

## Next steps

- Choose a pseudonym format and structure your data in [namespaces](namespaces.md).
- Turn on [access control](access-control.md) before exposing the service to anyone.
- Deploy it to Kubernetes with the Helm chart: [Production deployment](deployment/production.md).

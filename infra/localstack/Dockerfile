# LocalStack pinned by the Tech Lead (V0.md) with the messaging init script baked in, so the stack needs no bind
# mount (works the same from any Docker client). The script stays the ONLY queue definition.
FROM localstack/localstack:2026.10.7
COPY --chmod=755 init/ready.d/10-messaging.sh /etc/localstack/init/ready.d/10-messaging.sh

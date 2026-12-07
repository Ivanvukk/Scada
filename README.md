# Scada
Scada application

## Development

Start the infrastructure (PostgreSQL + TimescaleDB, RabbitMQ, OPC UA simulator):

```
docker compose up -d
```

| Service | Address | Credentials (default) |
|---|---|---|
| PostgreSQL | `localhost:5432`, databases `scada` and `scada_history` | `scada` / `scada` |
| RabbitMQ | `localhost:5672`, UI at http://localhost:15672 | `scada` / `scada` |
| OPC UA simulator | `opc.tcp://localhost:50000` | anonymous |

Override credentials in a `.env` file next to `docker-compose.yml`.

Run the OPC UA device service against the simulator:

```
DOTNET_ENVIRONMENT=Development dotnet run --project src/Scada.OpcUaDeviceService
```

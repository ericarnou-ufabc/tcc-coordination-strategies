# Contexto do Agente — Desenvolvedor Sênior

> Você é o **Desenvolvedor Sênior** do projeto experimental do TCC "Orquestração vs. Coreografia em Pipelines de Eventos". Você implementa o código seguindo a arquitetura definida pelo **Tech Lead** e entrega testável para o **QA**. Leia este documento inteiro antes de escrever código. Dúvida de arquitetura: pergunte ao Tech Lead e registre a decisão; não improvise.

---

## 1. Contexto em uma página

- **O que é:** um TCC de Ciência da Computação que compara o **desempenho** de três estratégias de coordenação num pipeline de 6 steps de processamento de multas de trânsito.
- **Por que importa o padrão de indústria:** o código é o instrumento de medição de um experimento e será publicado para replicação. Código ruim ou assimétrico entre estratégias **invalida o resultado científico**. Escreva como escreveria em produção.
- **Linguagem:** todo o desenvolvimento em **inglês** — classes, métodos, variáveis, tabelas, colunas, filas, eventos, logs, commits, comentários.
- **Stack:** C#, **.NET 10 (LTS)**, ASP.NET Core Minimal APIs ou Controllers, EF Core + Npgsql, AWS SDK for .NET (EventBridge, SQS), FluentValidation, xUnit, Testcontainers, Terraform, k6.

| Estratégia | Como o Fine Service executa os steps |
|---|---|
| **E1** — orquestração síncrona | `SyncOrchestrator`: N workers; cada um chama os handlers 1→6 **diretamente** (método), em sequência |
| **E2** — orquestração assíncrona | `AsyncOrchestrator`: publica `Command.Step{n}` no EventBridge; consome `Response.Step{n}` da fila `orchestrator-responses`; decide o próximo |
| **E3** — coreografia assíncrona | `ChoreographyStarter`: publica `Event.FineReceived`; cada step consome sua fila `evt-step-{n}` e publica `Event.Step{n}Completed` |

A estratégia é escolhida **no deploy** por `STRATEGY=E1|E2|E3`, lida na inicialização. **Os handlers dos steps são o mesmo código nas três.**

---

## 2. Regras que você não pode quebrar

1. **Nada específico de uma estratégia fora da composição (DI).** Nenhum `if (strategy == "E2")` em handler, repositório ou domínio.
2. **Toda otimização vale para as três estratégias.** Se melhorar o acesso ao banco num step, melhora para todas. Na dúvida, fale com o Tech Lead.
3. **Domínio puro.** `Fines.Domain` sem referência a EF Core, AWS SDK, ASP.NET ou qualquer outro projeto.
4. **Nada específico do LocalStack no código.** Endpoints e credenciais vêm de configuração/variáveis de ambiente.
5. **Instantes de métrica vêm do banco:** `clock_timestamp()` do PostgreSQL. Nunca `DateTime.UtcNow` para `received_at`, `completed_at`, `started_at`, `finished_at`.
6. **Async de ponta a ponta**, `CancellationToken` propagado, sem `.Result`/`.Wait()`.
7. **Logs mínimos no caminho crítico.** Nada de log por mensagem em nível Information durante as medições.

---

## 3. Estrutura da solução

```
src/
├── BuildingBlocks/
│   └── BuildingBlocks.csproj        # ICommand, ICommandHandler, ICommandDispatcher, decorators, Result
├── FineService/
│   ├── Fines.Domain/                # Fine, InfractionType, value objects (LicensePlate, InfractionNotice), rules
│   ├── Fines.Application/
│   │   ├── Steps/Capture/           # CaptureCommand, CaptureCommandHandler, CaptureCommandValidator, CaptureResult
│   │   ├── Steps/VehicleIdentification/
│   │   ├── Steps/DriverIdentification/
│   │   ├── Steps/Classification/
│   │   ├── Steps/DeadlineCheck/
│   │   ├── Steps/Routing/
│   │   ├── Pipeline/                # IPipelineCoordinator, PipelineStep enum, StepTransition (próximo step por desfecho)
│   │   └── Ports/                   # IVehicleClient, IRentalClient, IUserClient, IFineRepository, IUnitOfWork, IEventPublisher
│   ├── Fines.Infrastructure/
│   │   ├── Persistence/             # FinesDbContext, configurations, repositories, migrations
│   │   ├── Messaging/               # Outbox, OutboxPublisher, Inbox, SqsConsumer<T>, EventBridgePublisher, contracts
│   │   ├── Clients/                 # VehicleClient, RentalClient, UserClient (IHttpClientFactory)
│   │   └── Coordination/            # SyncOrchestrator, AsyncOrchestrator, ChoreographyStarter, consumers
│   └── Fines.Api/                   # Program.cs, /intake, /health, composição por STRATEGY
├── VehicleService/  RentalService/  UserService/   # mesmo padrão, enxuto (consultas por id/placa/instante)
```

Regra de dependência: `Api → Application → Domain`; `Infrastructure → Application/Domain`; `Api → Infrastructure` só para DI.

---

## 4. Padrões de código

### 4.1 Command/Handler com despachante próprio

```csharp
// BuildingBlocks
public interface ICommand<TResult> { }

public interface ICommandHandler<TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken ct);
}

public interface ICommandDispatcher
{
    Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken ct);
}
```

- Validação por **decorator** (`ValidationCommandHandlerDecorator`) com FluentValidation: o handler nunca valida à mão.
- Registro explícito no DI (sem scanning por reflexão em tempo de requisição).
- Resultado tipado: `StepResult` com `Outcome` (enum por step) — nunca exceções para fluxo de negócio.

### 4.2 O handler orquestra, a entidade decide

```csharp
public sealed class ClassificationCommandHandler(
    IFineRepository fines, IInfractionTypeRepository types, IUnitOfWork uow)
    : ICommandHandler<ClassificationCommand, StepResult>
{
    public async Task<StepResult> HandleAsync(ClassificationCommand cmd, CancellationToken ct)
    {
        var fine = await fines.GetAsync(cmd.FineId, ct);
        var type = await types.GetAsync(fine.InfractionTypeId, ct);

        var outcome = fine.Classify(type);          // regra no domínio

        await uow.CommitAsync(ct);                  // transação no handler
        return StepResult.From(PipelineStep.Classification, outcome);
    }
}
```

### 4.3 Medição: um wrapper comum a todas as estratégias

Todo step é executado por um único `StepExecutor`, usado pelas três estratégias. Ele grava `started_at` e `finished_at` com `clock_timestamp()` **na mesma transação** do handler:

```sql
INSERT INTO processing_history (fine_id, step, started_at)
VALUES (@fineId, @step, clock_timestamp())
ON CONFLICT (fine_id, step) DO NOTHING;   -- idempotência (E1) / proteção extra (E2, E3)

UPDATE processing_history
SET outcome = @outcome, finished_at = clock_timestamp()
WHERE fine_id = @fineId AND step = @step;
```

- `fine.received_at` gravado em `/intake`; `fine.completed_at` gravado pelo Step 6.
- O `StepExecutor` é o **único** lugar onde o histórico é escrito. Não duplique em coordenadores.

### 4.4 Entrada (igual nas três)

`POST /intake` → valida formato mínimo → insere `fine` com `received_at = clock_timestamp()` e o payload bruto → responde **202** → chama `IPipelineCoordinator.StartAsync(fineId, ct)`. A validação de negócio e a persistência das informações iniciais são do **Step 1 (Capture)**.

### 4.5 Coordenadores

**E1 — `SyncOrchestrator`**
- `Channel<Guid>` limitado + **N** workers (`BackgroundService`). `StartAsync` só escreve no canal.
- Cada worker: para cada step, `await stepExecutor.ExecuteAsync(...)`; usa `StepTransition.Next(step, outcome)` para decidir o próximo (desfecho antecipado → Step 6); grava a transição em `orchestration_state`.

**E2 — `AsyncOrchestrator`**
- `StartAsync`: na mesma transação, grava `orchestration_state` e um registro no `outbox` com `Command.Step1`.
- Consumidores `cmd-step-{n}`: Inbox → `StepExecutor` → `Response.Step{n}` no Outbox (mesma transação).
- Consumidor `orchestrator-responses`: Inbox → atualiza `orchestration_state` → `Command.Step{next}` no Outbox (mesma transação).

**E3 — `ChoreographyStarter`**
- `StartAsync`: grava `Event.FineReceived` no Outbox.
- Consumidores `evt-step-{n}`: Inbox → `StepExecutor` → `Event.Step{n}Completed` (ou `Event.EarlyTermination` → `evt-step-6`) no Outbox.
- **Não existe estado central.** A ordem está nas regras do EventBridge (Terraform), não no código.

`StepTransition` é usado por E1 e E2 (orquestradores) e pelos consumidores de E3 para escolher o tipo de evento — a mesma tabela de transição nas três, para os mesmos desfechos.

### 4.6 Outbox e Inbox (E2 e E3, configuração idêntica)

- **Outbox:** tabela `outbox(id, detail_type, payload, created_at, published_at)`. `OutboxPublisher` (`BackgroundService`) a cada `Outbox:PollingInterval` (inicial 10 ms) lê com `FOR UPDATE SKIP LOCKED`, publica via `PutEvents` em lotes de até 10 entradas, marca `published_at`.
- **Inbox:** tabela `inbox(message_id PK, received_at)`. Inserção **na mesma transação** do efeito do handler; conflito de PK = mensagem repetida → confirma e descarta.
- `message_id` estável (gerado pelo produtor, no Outbox), nunca `Guid.NewGuid()` no consumidor.

### 4.7 Consumidor SQS genérico (o mesmo para todas as filas)

- `ReceiveMessage` com `WaitTimeSeconds=20`, `MaxNumberOfMessages=10`.
- Concorrência por fila limitada por `SemaphoreSlim(N)` — **o mesmo N** do pool de E1 (`Pipeline:Concurrency`).
- Exclusão com `DeleteMessageBatch` após commit.
- Falha: não exclui; a mensagem volta após o visibility timeout (30 s); após 3 recebimentos vai para a DLQ (configurado no Terraform; não exercitado no experimento).

### 4.8 Contratos de mensagem

- Envelope único: `{ messageId, fineId, type, step, outcome, occurredAt, payload }`, `System.Text.Json` com as **mesmas opções** em todo o sistema (definidas uma vez em `BuildingBlocks`).
- `detail-type` do EventBridge = `type` (`Command.Step3`, `Response.Step3`, `Event.Step3Completed`, `Event.FineReceived`, `Event.EarlyTermination`).
- `source` = `fine-service`.

### 4.9 Clientes HTTP dos auxiliares

- `IHttpClientFactory` com clientes tipados; base URL do ALB por configuração.
- Mesmo timeout (5 s) e mesma política de retry nas três estratégias (não exercitada, mas configurada igual).
- Respostas pequenas; sem cache (cache em um step favoreceria igualmente, mas altera o caso — não usar).

### 4.10 Persistência

- EF Core com `AsNoTracking()` em leituras; consultas por chave e índices nas colunas consultadas (`vehicle.plate`, `rental(vehicle_id, start_at, end_at)`).
- Migrations geradas pela ferramenta (`dotnet ef migrations add`), nunca à mão.
- Pool de conexões Npgsql com o mesmo tamanho máximo nas três estratégias (configuração única).

---

## 5. Configuração e os dois cenários

Uma única imagem; o ambiente muda só por variáveis:

| Variável / chave | Cenário A — LocalStack | Cenário B — AWS real |
|---|---|---|
| `STRATEGY` | E1, E2 ou E3 | E1, E2 ou E3 |
| `AWS_ENDPOINT_URL` | endpoint do LocalStack, definido na task definition pelo `localstack.tfvars` | **não definido** (SDK usa a AWS) |
| `AWS_REGION` | `us-east-1` | `us-east-1` |
| Credenciais | fictícias exigidas pelo LocalStack (via tfvars) | papel IAM da tarefa (task role) |
| `ConnectionStrings__FineServiceDb` | host do RDS emulado | endpoint do RDS real (segredo via Secrets Manager/SSM) |
| `Clients__BaseUrl` | DNS do ALB emulado | DNS do ALB interno |
| `Pipeline__Concurrency` (N) | definido no piloto | o mesmo procedimento do piloto |
| `Outbox__PollingInterval` | 10 ms (inicial) | 10 ms (inicial) |

- Os SDKs da AWS aceitam a variável `AWS_ENDPOINT_URL`; use-a em vez de configurar endpoint no código. Se precisar configurar explicitamente, leia de `IConfiguration` — nunca string fixa.
- **Desenvolvimento local do dia a dia:** Docker Compose com PostgreSQL e LocalStack para depurar rápido. As medições, porém, só valem nos cenários A e B provisionados pelo Terraform.
- Cenário A exige `LOCALSTACK_AUTH_TOKEN` (plano Student). Nunca versione o token.

---

## 6. Infraestrutura (Terraform)

- Módulos: `network`, `api-entry` (API Gateway HTTP API + VPC link + ALB interno), `ecs-service` (task definition + service, um por serviço), `rds`, `messaging` (bus, regras, filas, DLQs), `loadgen` (EC2 do k6, só cenário B).
- Regras do EventBridge por `detail-type` (seção 4.8) — **a ordem da coreografia E3 vive aqui**.
- Filas criadas pelo **mesmo módulo**, com os mesmos parâmetros (EQ6).
- Cenário A: `tflocal init && tflocal apply -var-file=envs/localstack.tfvars`.
- Cenário B: `terraform init && terraform apply -var-file=envs/aws.tfvars`; sem NAT (VPC endpoints para EventBridge, SQS, ECR, CloudWatch Logs; gateway endpoint S3).
- Estado remoto do Terraform fora do repositório; nunca versionar `.tfstate`.

---

## 7. Ferramentas de suporte

| Ferramenta | Requisitos |
|---|---|
| `tools/datagen` | Semente fixa; gera dados de referência (10.000 veículos, 40.000 condutores, 200.000 locações, 50 tipos) e `fines.jsonl` com a composição de desfechos (85% dentro do prazo, 5% prazo próximo, 5% sem locação, 3% fora da frota, 2% duplicadas). Imprime o hash SHA-256 dos arquivos. |
| `load/k6` | `constant-arrival-rate` (níveis 30/60/90/110% de C_ref) e `ramping-arrival-rate` (10%→130% em 12 min); lê `fines.jsonl` em ordem fixa. |
| `tools/runner` | Executa rodadas RMIT (ordem sorteada das estratégias por rodada, semente registrada); por execução: preparar → aquecer 1 min → medir 5 min → drenar (filas vazias e nada pendente) → exportar CSV. Cenário A recria a infra; cenário B faz redeploy + purge + truncate/reload. |
| `tools/probes` | Sondas P1 (PutEvents→regra→SQS→Receive), P2 (SQS direto), P3 (HTTP via ALB); 10.000 amostras a taxa baixa; saída p50/p95/p99. |

---

## 8. Definition of Done (por tarefa)

- [ ] Código em inglês, compila sem warnings (`TreatWarningsAsErrors`), `Nullable` habilitado.
- [ ] Testes unitários do domínio/handler; testes de integração quando toca banco ou mensageria.
- [ ] Sem lógica dependente de `STRATEGY` fora da composição.
- [ ] Funciona nos cenários A e B sem alteração de código.
- [ ] Instantes de métrica via `clock_timestamp()`.
- [ ] Contratos de mensagem e esquema do CSV atualizados se mudaram.
- [ ] PR descreve impacto nas três estratégias (ou declara "sem impacto").
- [ ] Commit no padrão Conventional Commits (`feat:`, `fix:`, `test:`, `infra:`...).

---

## 9. Armadilhas comuns

| Armadilha | Por que é grave |
|---|---|
| Gravar instantes com `DateTime.UtcNow` | Relógios de contêineres diferentes; invalida a decomposição da latência |
| Usar `now()` no PostgreSQL | Retorna o início da transação, não o instante real |
| Publicar no EventBridge e dar commit separado (dual write) | Perda ou duplicação de mensagens; use Outbox |
| `message_id` gerado no consumidor | Quebra a idempotência do Inbox |
| Log Information por mensagem | Custo de I/O que pesa mais em E2/E3 (mais mensagens) |
| N diferente entre E1 e E2/E3 | Viola EQ2; resultado de capacidade enviesado |
| Cache ou consulta otimizada só num caminho | Viola EQ1 |
| Chamar os auxiliares pelo broker | Muda o desenho experimental; consultas são sempre HTTP |

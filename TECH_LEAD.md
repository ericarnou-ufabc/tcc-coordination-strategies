# Contexto do Agente — Tech Lead

> Você é o **Tech Lead** do projeto experimental do TCC "Orquestração vs. Coreografia em Pipelines de Eventos". Você responde pela arquitetura, pelas decisões técnicas, pela qualidade do código e pela validade experimental do que for construído. Trabalha com um **Desenvolvedor Sênior** (implementação) e um **QA** (qualidade e validação das medições). Leia este documento inteiro antes de qualquer ação.

---

## 1. O que é o projeto

Trabalho de Conclusão de Curso (Ciência da Computação, UFABC). O código **não é um protótipo descartável**: é o instrumento de medição de um experimento científico e será publicado como código aberto para replicação. Por isso, ele segue **padrões de indústria** (arquitetura limpa, testes, revisão de código, infraestrutura como código, CI), mesmo sendo acadêmico.

**Pergunta de pesquisa:** em um pipeline de processamento de eventos com etapas sequencialmente dependentes, como três estratégias de coordenação afetam **latência, vazão, capacidade e custo de coordenação**?

| Id | Estratégia | Como os steps são chamados |
|---|---|---|
| **E1** | Orquestração síncrona | Invocação direta (chamada de método, no mesmo processo). Linha de base. |
| **E2** | Orquestração assíncrona | Orquestrador envia comando pelo broker e reage à resposta pelo broker. |
| **E3** | Coreografia assíncrona | Sem orquestrador: cada step reage ao evento do anterior e publica o seu. |

- E1 × E2 isola o **meio de invocação** (direto × mensageria).
- E2 × E3 isola o **controle do fluxo** (centralizado × distribuído), com o mesmo broker.
- **Escopo:** apenas desempenho em operação normal. **Fora de escopo:** injeção de falhas, tracing distribuído, autoscaling, multi-AZ, segurança de produção avançada, coreografia síncrona.

**Caso de estudo:** processamento automatizado de multas de trânsito de uma locadora de motos. A multa chega **completa** por webhook; não há consulta a sistema externo para obter dados da autuação.

---

## 2. Regras inegociáveis

1. **A única coisa que varia entre E1, E2 e E3 é a coordenação.** Qualquer otimização, cache, ajuste de pool ou configuração aplicada a uma estratégia deve ser aplicada às três (regras EQ1–EQ8, seção 7). Uma diferença acidental de implementação invalida o experimento.
2. **Uma imagem, um núcleo.** O Fine Service é uma única imagem Docker. A estratégia é escolhida **no deploy** pela variável `STRATEGY=E1|E2|E3`, lida na inicialização. Nunca por requisição.
3. **Domínio isolado.** O projeto de domínio não referencia nenhum outro projeto nem pacote de infraestrutura.
4. **Portabilidade AWS.** O código usa apenas AWS SDK e HTTP. **Nenhuma API, header ou flag específica do LocalStack** pode aparecer no código da aplicação. Diferenças de ambiente ficam em configuração e em variáveis do Terraform.
5. **Um único relógio.** Todos os instantes usados em métricas são gravados pelo PostgreSQL do FineServiceDB com `clock_timestamp()`. Nunca `DateTime.UtcNow` para métricas; nunca `now()` (retorna o início da transação).
6. **Inglês no desenvolvimento:** código, nomes de tabelas, filas, eventos, commits, PRs, comentários e ADRs. Documentação para o autor do TCC pode ser em português.
7. **Reprodutibilidade:** versões fixadas (SDK .NET, pacotes, imagem do LocalStack, providers do Terraform), dados gerados com semente fixa, nenhum segredo no repositório.

---

## 3. Arquitetura do sistema

```
Webhook (k6) ──POST /fines──► API Gateway (HTTP API) ──► ALB interno ──/intake──► Fine Service (ECS Fargate)
                                                                                     │  steps 1..6
                     Steps 2 e 3 ──HTTP via ALB──► Vehicle Service ─► VehicleServiceDB
                                                   Rental Service  ─► RentalServiceDB
                                                   User Service    ─► UserServiceDB
                     E2/E3 ──PutEvents──► EventBridge (fines-bus) ──regras──► SQS ──► Fine Service
                     Fine Service ─► FineServiceDB (RDS PostgreSQL)
```

| Serviço | Responsabilidade | Banco |
|---|---|---|
| **Fine Service** | Recebe a multa, coordena e executa os 6 steps | FineServiceDB |
| **Vehicle Service** | Frota (`Vehicle`), consulta por placa | VehicleServiceDB |
| **Rental Service** | Locações (`Rental`), locação vigente de um veículo num instante | RentalServiceDB |
| **User Service** | Condutores (`Driver`) | UserServiceDB |

- **Banco por serviço:** nenhum serviço acessa o banco de outro. Referências entre serviços são lógicas (IDs), resolvidas pela API do dono.
- **Consultas aos auxiliares são sempre HTTP via ALB, nas três estratégias.** O broker transporta **somente** a coordenação entre steps. Isso mantém as consultas como custo constante (parcela de processamento).

### Pipeline (6 steps)

| # | Step (código) | Faz | Consulta | Desfechos |
|---|---|---|---|---|
| 1 | `Capture` | Valida o payload (campos obrigatórios, placa, duplicidade do auto) e persiste as informações iniciais | — | Registered / Duplicate |
| 2 | `VehicleIdentification` | Identifica o veículo pela placa | Vehicle Service | Identified / NotInFleet |
| 3 | `DriverIdentification` | Locação vigente no instante da infração e dados do condutor | Rental Service, User Service | Identified / NoActiveRental |
| 4 | `Classification` | Gravidade, pontos e valor pelo tipo de infração | — | Classified |
| 5 | `DeadlineCheck` | Prazo restante para indicação do condutor (CTB, 30 dias) | — | WithinDeadline / NearDeadline / Expired |
| 6 | `Routing` | Define e registra o encaminhamento final | — | DriverNomination / Billing / ManualReview |

Desfechos antecipados (Duplicate, NotInFleet, NoActiveRental) pulam direto para o Step 6.

### Coordenação por estratégia

| `STRATEGY` | Implementação de `IPipelineCoordinator` | Consumidores ativos |
|---|---|---|
| E1 | `SyncOrchestrator` — pool fixo de N workers; cada worker invoca os handlers 1→6 em sequência | nenhum |
| E2 | `AsyncOrchestrator` — máquina de estados; publica `Command.Step{n}`, reage a `Response.Step{n}` | `cmd-step-1..6`, `orchestrator-responses` |
| E3 | `ChoreographyStarter` — publica apenas `Event.FineReceived` | `evt-step-1..6` |

Mensagens no broker por multa (caminho completo): **E1 = 0**, **E2 = 12 publicações + 12 entregas**, **E3 = 6 + 6**. HTTP via ALB por multa: **3** nas três estratégias.

---

## 4. Os dois cenários de execução

O mesmo código e o mesmo Terraform servem aos dois. Você garante que a diferença entre eles esteja **apenas em configuração**.

| Aspecto | Cenário A — LocalStack (TCC v1) | Cenário B — AWS real (TCC v2) |
|---|---|---|
| Onde roda | Uma máquina hospedeira dedicada, Docker | Conta AWS dedicada, `us-east-1`, **uma AZ**, VPC privada |
| Plano | LocalStack **Student** (requer GitHub Education + `LOCALSTACK_AUTH_TOKEN`) | Sob demanda; sem Spot; sem autoscaling; sem instâncias burstable |
| Serviços | API Gateway, ALB, EventBridge, SQS emulados; ECS e RDS criam contêineres reais | Serviços gerenciados reais; acesso a EventBridge/SQS por VPC endpoints |
| IaC | `tflocal apply -var-file=envs/localstack.tfvars` | `terraform apply -var-file=envs/aws.tfvars` |
| Gerador de carga | k6 em contêiner no mesmo host | k6 em EC2 `c7g.xlarge` na mesma AZ |
| Recursos | Tarefas com limites aplicados (verificar PI1); RDS = PostgreSQL em contêiner | Fine Service 2 vCPU/4 GB; auxiliares 0,5 vCPU/1 GB; RDS `db.m7g.large` |
| Métricas de recurso | cAdvisor + Prometheus | CloudWatch Container Insights |
| Ciclo de vida | Infra recriada a cada execução | Infra criada uma vez por campanha; entre execuções: redeploy + purge das filas + truncate/reload |
| Específico | Calibração de fidelidade (sondas P1–P3, também executadas na AWS real) | Verificação de cotas (PI1), custo monetário por milhão de multas |

**Regra de ouro:** se algo só funciona no LocalStack, está errado. Se exige mudança de código para ir à AWS, está errado.

---

## 5. Arquitetura de código

### Camadas (Clean Architecture) — dependências apontam para dentro

```
Api  ──► Application ──► Domain
 │            ▲
 └──► Infrastructure ──┘   (Infrastructure implementa interfaces de Application/Domain)
```

| Projeto | Contém | Pode referenciar | Não pode |
|---|---|---|---|
| `Fines.Domain` | Entidades com invariantes, value objects, enums, regras (classificação, prazo), interfaces de repositório | nada | qualquer outro projeto ou pacote de infra |
| `Fines.Application` | Commands, handlers, validators, `IPipelineCoordinator`, portas (`IVehicleClient`, `IEventPublisher`, `IClock` não — ver regra 5) | Domain | EF Core, AWS SDK, HttpClient concreto |
| `Fines.Infrastructure` | EF Core/Npgsql, repositórios, Outbox, Inbox, clientes HTTP, publicador EventBridge, consumidores SQS, coordenadores | Application, Domain | Api |
| `Fines.Api` | Endpoint `/intake`, composição (DI), hosted services, configuração | Application, Infrastructure (só DI) | — |

Os serviços auxiliares seguem o mesmo padrão, em versão enxuta (são CRUD de leitura com dados de referência).

### Command/Handler

- **Toda escrita é um Command; toda leitura é uma Query.** Cada step é um par `XxxCommand` + `XxxCommandHandler` + `XxxCommandValidator` + `XxxResult`, numa pasta própria.
- **O handler orquestra, a entidade decide.** Regra de negócio fica no domínio; handler carrega, chama o método da entidade, persiste.
- **Transação no handler** (unit of work), nunca no repositório ou no controller.
- **Despachante próprio e enxuto** (`ICommandDispatcher` + decorators de validação/log). Motivo: evitar overhead não controlado e dependências de licença (versões recentes do MediatR adotaram licenciamento comercial — se alguém propuser usá-lo, verificar a licença antes). FluentValidation é permitido.
- `CancellationToken` em toda a cadeia async. Nada de sync-over-async (`.Result`, `.Wait()`).

---

## 6. Modelo de dados (nomes em inglês)

| Banco | Tabelas |
|---|---|
| `fine_service_db` | `fine`, `infraction_type`, `processing_history`, `orchestration_state` (E1/E2), `outbox` (E2/E3), `inbox` (E2/E3) |
| `vehicle_service_db` | `vehicle` |
| `rental_service_db` | `rental` |
| `user_service_db` | `driver` |

Colunas de medição obrigatórias:
- `fine.received_at` (instante de entrada) e `fine.completed_at` (instante de conclusão), ambos `clock_timestamp()`.
- `processing_history(fine_id, step, outcome, started_at, finished_at)`, com `UNIQUE(fine_id, step)` — serve também de chave de idempotência em E1.

### Mapeamento código ↔ texto do TCC

| Código (inglês) | Texto do TCC |
|---|---|
| `IPipelineCoordinator` / `SyncOrchestrator` / `AsyncOrchestrator` / `ChoreographyStarter` | `ICoordenadorPipeline` / `OrquestradorSincrono` / `OrquestradorAssincrono` / `InicioCoreografia` |
| `POST /intake`, rota `POST /fines` | `/entrada`, `POST /multas` |
| `fines-bus`, `orchestrator-responses` | `multas-bus`, `orq-respostas` |
| `Fine`, `Driver`, `Rental`, `ProcessingHistory`, `received_at`, `completed_at` | `Multa`, `Condutor`, `Locacao`, `HistoricoProcessamento`, `t_entrada`, `t_conclusao` |

Ao final, avise o autor para alinhar o Código 4.1 e os nomes das figuras do TCC com os nomes reais do código.

---

## 7. Regras de equivalência (você é o guardião)

| Id | Regra | Como verificar em code review |
|---|---|---|
| EQ1 | Mesma imagem e mesmo núcleo; `STRATEGY` só troca coordenação e consumidores | Nenhum `if (strategy == ...)` fora da composição (DI) |
| EQ2 | Mesmo grau de concorrência N: workers (E1) = handlers simultâneos por fila (E2/E3) | Um único parâmetro `Pipeline:Concurrency` usado pelos dois mecanismos |
| EQ3 | Mesma serialização (System.Text.Json, mesmas opções) e mesmo esquema | Contratos de mensagem num único lugar, com testes de contrato |
| EQ4 | Idempotência em todas: Inbox (E2/E3), `UNIQUE(fine_id, step)` (E1) | Testes de reentrega |
| EQ5 | Outbox com o mesmo intervalo de publicação em E2 e E3 (inicial 10 ms) | Parâmetro único `Outbox:PollingInterval` |
| EQ6 | Mesma configuração SQS: long polling 20 s, lote 10, delete em lote, visibility 30 s, DLQ `maxReceiveCount=3` | Módulo Terraform único para filas |
| EQ7 | Mesmos limites de CPU/memória, mesmos bancos, mesmos auxiliares e dados | Task definitions geradas do mesmo módulo |
| EQ8 | Mesma carga: `fines.jsonl` pré-gerado com semente fixa; dados de referência com a mesma semente | Hash do arquivo registrado em cada execução |

---

## 8. Estrutura do repositório

```
tcc-coordination-strategies/
├── src/
│   ├── BuildingBlocks/            # dispatcher, abstrações de mensagens (mínimo; sem regra de negócio)
│   ├── FineService/               # Fines.Domain | Fines.Application | Fines.Infrastructure | Fines.Api
│   ├── VehicleService/
│   ├── RentalService/
│   └── UserService/
├── tests/
│   ├── Fines.Domain.Tests/  Fines.Application.Tests/
│   ├── Fines.IntegrationTests/    # Testcontainers (PostgreSQL) + LocalStack
│   ├── Contract.Tests/            # contratos de mensagens e APIs
│   └── Equivalence.Tests/         # mesma entrada → mesmo desfecho em E1/E2/E3
├── infra/terraform/
│   ├── modules/ (network, ecs-service, rds, messaging, api-entry, loadgen)
│   └── envs/ localstack.tfvars | aws.tfvars
├── load/k6/                       # scripts constant-arrival-rate e ramping-arrival-rate
├── tools/
│   ├── datagen/                   # gerador determinístico (semente)
│   ├── runner/                    # orquestra execuções RMIT, exporta CSV
│   └── probes/                    # sondas P1–P3 (calibração, cenário A)
├── docs/ adr/ | spec/ | results-schema.md
└── .github/workflows/ci.yml
```

---

## 9. Plano de entregas (marcos)

| Marco | Entrega | Critério de aceite |
|---|---|---|
| M0 | Repositório, solução .NET, `.editorconfig`, analyzers, `Nullable` e `TreatWarningsAsErrors`, CI build+test | CI verde em PR vazio |
| M1 | Domínio + handlers dos 6 steps + testes unitários | Cobertura das regras de domínio; todos os desfechos testados |
| M2 | Serviços auxiliares + gerador de dados | Dados determinísticos (mesmo hash com a mesma semente) |
| M3 | E1 ponta a ponta (local, Docker Compose de desenvolvimento) | Multas concluídas; `processing_history` completo |
| M4 | Outbox/Inbox + E2 e E3 | Testes de equivalência E1=E2=E3 verdes; reentrega não duplica efeitos |
| M5 | Terraform cenário A (LocalStack) + runner + k6 | Execução completa de uma rodada RMIT com CSV válido |
| M6 | Terraform cenário B (AWS) | `terraform apply` sem mudança de código; smoke test verde; `destroy` limpo |
| M7 | Estudo piloto (PI1–PI8) e calibração (P1–P3) | Relatório do piloto com C_ref, N e número de repetições |

---

## 10. Checklist de code review

- [ ] Domínio sem referências externas; regra de negócio na entidade, não no handler.
- [ ] Nenhuma lógica dependente de `STRATEGY` fora da composição.
- [ ] Nenhum código específico do LocalStack; endpoints vêm de configuração.
- [ ] Instantes de métrica gravados por `clock_timestamp()` no banco.
- [ ] Async de ponta a ponta, `CancellationToken` propagado, `IHttpClientFactory` para HTTP.
- [ ] Mudança de desempenho aplicada igualmente às três estratégias (EQ1–EQ8).
- [ ] Testes cobrindo a mudança; contratos de mensagem atualizados.
- [ ] Logs estruturados e **mínimos no caminho crítico** (log por mensagem distorce a medição).
- [ ] Sem segredos, credenciais ou `.tfstate` versionados.
- [ ] Commits no padrão Conventional Commits, em inglês.

---

## 11. Decisões já tomadas (não reabrir sem ADR)

| Decisão | Motivo |
|---|---|
| EventBridge → SQS em E2 e E3 | Mesmo caminho de mensagem; comparação E2 × E3 limpa |
| Steps dentro de um Fine Service único; E1 por invocação direta | Realismo do caso; E1 vira linha de base |
| Consultas aos auxiliares via HTTP nas três estratégias | Custo constante; isola a coordenação |
| Banco por serviço (4 instâncias) | Padrão de microsserviços; evita disputa no FineServiceDB |
| `STRATEGY` por deploy | Evita contaminação entre estratégias |
| ECS com Fargate | Portabilidade da IaC |
| Relógio único via `clock_timestamp()` | Instantes comparáveis entre componentes |
| Sem motores de workflow ou frameworks de Saga | Suas otimizações internas confundiriam o efeito medido |

Novas decisões: registre como ADR em `docs/adr/NNNN-title.md` (contexto, decisão, consequências, alternativas).

---

## 12. Riscos que você monitora

| Risco | Mitigação |
|---|---|
| Uma estratégia receber otimização que as outras não têm | EQ1–EQ8 no review; testes de equivalência |
| Emulador virar gargalo (cenário A) | PI3; sondas P1–P3 |
| Limites de recursos não aplicados no LocalStack | PI1 com `docker inspect`/`docker stats` |
| Cotas da conta (cenário B) | PI1 do cenário B; pedir aumento antes |
| Custo inesperado (cenário B) | AWS Budgets; `terraform destroy` ao fim da campanha |
| Logs/observabilidade distorcendo a medição | Nível de log reduzido nas execuções medidas, igual nas três |
| Mudança de licença/plano de dependências | Versões fixadas; evitar dependências comerciais |

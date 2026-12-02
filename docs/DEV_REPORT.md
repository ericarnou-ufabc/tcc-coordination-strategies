# Relatório de Desenvolvimento — Orquestração vs. Coreografia em Pipelines de Eventos

Documento-base para trechos do TCC. Registra **fatos verificáveis** (data, commit, comando, arquivo, número medido) sobre como o instrumento de medição foi construído.

## Regras deste arquivo

- Prosa em português; nomes de código, tabelas, filas, comandos e arquivos em inglês, entre crases.
- Nunca estimar nem arredondar sem dizer. Número medido vem com o comando ou a consulta que o produziu.
- Cada papel escreve **apenas nas suas seções** (dono indicado no título). Seções compartilhadas (4, 8, 9) e o registro cronológico (10) **só recebem acréscimos**: não se apaga nem se reescreve linha de outro papel; correções entram como nova linha que referencia a anterior.
- Toda divergência entre implementação e metodologia do TCC vai para a seção 8 (o que mudou, por quê, impacto na validade).
- Ao fim de cada marco (M0–M7) o Tech Lead revisa o relatório, consolida as seções 8 e 9 e atualiza a seção 1.
- Datas no formato AAAA-MM-DD, fuso de Brasília (UTC−03:00) salvo indicação. Commits citados pelo hash curto (7 caracteres).

---

## 1. Visão geral e estado atual
*Dono: Tech Lead*

**Objetivo do código.** Instrumento de medição do experimento que compara três estratégias de coordenação de um pipeline de 6 steps sequencialmente dependentes (processamento de multas de trânsito de uma locadora de motos): E1, orquestração síncrona por invocação direta (linha de base); E2, orquestração assíncrona por mensageria; E3, coreografia assíncrona. A única variável entre E1, E2 e E3 é a coordenação (regras EQ1–EQ8, seção 4). Métricas: latência, vazão, capacidade e custo de coordenação, em dois cenários: A (LocalStack) e B (AWS real).

**Estado em 2026-11-27 (M0 aceito; M1 concluído pelo time, aguardando supervisão; `main` em `bc18775`).** Repositório: `github.com/ericarnou-ufabc/tcc-coordination-strategies` (privado). Supervisão do M0 (Supervisor, 2026-11-27): **aprovado com ressalvas** (esta seção desatualizada, corrigida aqui; T-03; D-01 a D-03 e T-02 escalados ao autor).

| Marco | Situação | Evidência |
|---|---|---|
| M0 — repositório, solução, regras de build, CI | **Aceito.** Critério "CI verde em PR vazio" verificado: PR #1 (commit vazio `3859af0`), run 45933470405, job `build-test` com sucesso em 44 s (2026-11-27T03:19:13Z–03:20:02Z). Defeito do M0 (lock files com entrada `BuildingBlocks` residual) corrigido no PR #2, que também acrescentou ao CI a verificação de frescor dos lock files | PRs #1, #2; seção 10 |
| M1 — domínio + 6 handlers + testes unitários | **Concluído pelo time; aguardando a supervisão.** Todas as tarefas mescladas (SD-01..08: PRs #4, #11, #15; QA-01..05: PRs #3, #7 e revisões). Run 45999440097 da `main` em `bc18775` (2026-11-27T12:32:05Z): sucesso; testes 495/495; gate de cobertura: `Fines.Domain`, `Fines.Application` e `BuildingBlocks` 100% de linhas e de ramos (mínimos 90% e 100%); `Fines.Api` 0%, fora do gate até o M3. Verificação negativa do gate: PR #14 (rascunho, não mesclado), run 45998864861 reprovou no passo "Coverage gate" (`Fines.Domain` ramos 97,67%). Tabela desfecho × step → teste e prova da tabela de transição única na seção 4 | PRs #3–#15; seções 4, 5 e 10 |
| M2–M7 | Não iniciados | — |

**Verificações feitas no M0.** Máquina de desenvolvimento: Windows 11 Home 10.0.26300, SDK .NET 10.0.404. Clone limpo em Linux: WSL2 Ubuntu, kernel 6.18.58.1-microsoft-standard-WSL2, SDK .NET 10.0.404.

| Verificação | Onde | Comando | Resultado |
|---|---|---|---|
| Build sem avisos | Windows | `dotnet build -c Release` | 0 avisos, 0 erros |
| Testes | Windows, antes do merge | `dotnet test -c Release` | total 1, aprovados 1, falhas 0 |
| Testes | Windows, após o merge e recompilação limpa | `dotnet test -c Release` | total 1, **falha 1**: `FileLoadException ... Uma política de Controle de Aplicativo bloqueou este arquivo (0x800711C7)` ao carregar `Fines.Domain.dll`. Causa: Smart App Control do Windows ligado (`VerifiedAndReputablePolicyState = 1`). Problema do ambiente, não do código |
| Formatação | Windows e Linux | `dotnet format --verify-no-changes` | código de saída 0 |
| Restauração com lock files | Windows e Linux | `dotnet restore --locked-mode` | código de saída 0 |
| Passos do CI em clone limpo de `main` (`2f79c73`) | Linux (WSL) | restore → format → build → test, como em `ci.yml` | 0 erros; testes total 1, falhas 0. 117 avisos `NETSDK1188` (locale `zh-hant` não reconhecido em recursos de `Microsoft.Testing.Platform.MSBuild` 2.5.2), atribuídos ao contorno `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` usado porque a distribuição WSL não tem `libicu`; a confirmar no runner do GitHub, que tem ICU |
| Aviso vira erro (verificação negativa) | Windows | variável não usada inserida em `Fines.Domain` | `error CS0219`, build falha |
| Regra de nomes aplicada no build (verificação negativa) | Windows | campo privado sem `_` inserido em `Fines.Domain` | `error IDE1006`, build falha |
| Teste A-01 detecta violação (verificação negativa) | Windows | `Fines.Domain` passa a referenciar `BuildingBlocks` | teste falha (`Assert.Empty() Failure`), código de saída 2 |

**Pendências herdadas do M0:** (1) fixar as GitHub Actions por SHA de commit (T-03; ressalva do Supervisor; prazo: até o fim do M2); (2) testes no Windows continuam bloqueados pelo Smart App Control; a referência é o CI e a WSL (seção 6.6).

**Plano a partir de 2026-12-01 (ADR 0016, decisão do autor):** o cenário B (AWS real) passa a ser o caminho principal do experimento, coberto por US$ 200 de crédito AWS. A medição do cenário A (LocalStack em host dedicado) e a calibração P1–P3 ficam **adiadas e opcionais**. O LocalStack continua no desenvolvimento e no CI. Ordem das fases (`docs/tasks/PLAN.md`): **CÓDIGO** (v0: Compose + equivalência E1=E2=E3) → **INFRAESTRUTURA** (Terraform do cenário B; o módulo `messaging` passa a ser a única definição de filas, também aplicado ao LocalStack via `tflocal`) → **TESTE** (k6, runner com V-01..V-10 e colunas da T-08, smoke S-01..S-06, piloto PI1–PI8 e campanha D19 na AWS).

---

## 2. Decisões de arquitetura — resumo dos ADRs
*Dono: Tech Lead*

Os ADRs ficam em `docs/adr/` (em inglês). Resumo:

| ADR | Decisão | Por quê | Efeito no experimento |
|---|---|---|---|
| 0001 | Decisões registradas como ADR; uma decisão aceita só muda por novo ADR | Rastreabilidade para replicação | — |
| 0002 | E2 e E3 usam o mesmo caminho: `PutEvents` → barramento `fines-bus` → regras por `detail-type` → SQS | Comparação E2 × E3 isola o controle do fluxo, com o mesmo transporte | E2: 12 publicações + 12 entregas por multa completa; E3: 6 + 6. Exige a sonda P1 no cenário A |
| 0003 | Os 6 steps ficam num único Fine Service; E1 chama os handlers por método | E1 como linha de base de invocação direta | Resultados não se generalizam para steps implantados como serviços separados (limitação de escopo) |
| 0004 | Consultas aos auxiliares (Vehicle, Rental, User) sempre por HTTP via ALB, nas três estratégias | Custo de consulta constante; o broker transporta só coordenação | 3 chamadas HTTP por multa completa em E1, E2 e E3; sonda P3 |
| 0005 | Um banco PostgreSQL por serviço (quatro instâncias) | Evitar disputa no `fine_service_db`; padrão de microsserviços | Custo de 4 instâncias RDS no cenário B; memória do host no cenário A (PI8) |
| 0006 | Estratégia escolhida no deploy por `STRATEGY`, lida só na composição | Evitar consumidores de outra estratégia ativos | Mesma imagem para E1/E2/E3 (EQ1); troca exige redeploy |
| 0007 | ECS com Fargate, task definitions de um módulo Terraform único | Mesma IaC em A e B; limites explícitos de CPU/memória | No cenário A, aplicação dos limites deve ser verificada (PI1) |
| 0008 | Relógio único: instantes de métrica gravados com `clock_timestamp()` no `fine_service_db` | Relógios de contêineres diferentes não são comparáveis; `now()` retorna o início da transação | Decomposição da latência usa um só relógio |
| 0009 | Sem motores de workflow nem frameworks de Saga; despachante próprio | Otimizações internas desses produtos confundiriam o efeito medido | Resultados valem para coordenação implementada à mão (limitação de escopo) |
| 0010 | Regras de negócio dos 6 steps (payload, placa, duplicidade, classificação, prazo, roteamento, transições) | Desfecho deve ser função determinística da entrada, igual nas três estratégias | Ver divergências D-01 a D-03 (seção 8). Valores marcados **[author review]** dependem de confirmação do autor |
| 0011 | SDK .NET 10.0.404 fixado; analyzers e warnings como erro; gestão central de pacotes com lock files; xUnit v3 sobre Microsoft.Testing.Platform; CI no GitHub Actions; sem pacotes de licença comercial | Reprodutibilidade (regra 7 do Tech Lead) | Replicar exige exatamente o SDK 10.0.404 |

---

## 3. Implementação por componente
*Dono: Desenvolvedor Sênior*

### 3.1 Domínio (`Fines.Domain`)

Projeto sem nenhuma referência a outro projeto ou pacote (regra 3; verificado pelo teste A-01). Todos os tipos foram escritos por TDD: o teste foi escrito primeiro, a falha foi observada (erro de compilação pelo tipo inexistente ou asserção falhando) e só então veio o código mínimo para passar.

**Garantia de mesma implementação nas três estratégias.** O domínio é uma biblioteca pura, chamada pelos handlers dos steps, que por sua vez são os mesmos em E1, E2 e E3. Nenhum tipo do domínio conhece a estratégia, o transporte ou o relógio: não há leitura de `DateTime.UtcNow` (regra A-05), e todo instante usado em regra (ex.: `deliveredAt` no R6) vem da entrada.

#### 3.1.1 Value objects (M1-SD-02, commit `6f9ef1d`)

| Tipo | O que faz | Como foi implementado |
|---|---|---|
| `LicensePlate` | Placa normalizada de 7 caracteres (ADR 0010, R3) | `readonly record struct` (igualdade por valor, sem alocação). `TryParse` faz `Trim`, maiúsculas invariantes, remove `-` e espaços e valida com uma única expressão regular `^[A-Z]{3}[0-9][A-Z0-9][0-9]{2}$`, que aceita o formato antigo (`ABC1234`) e o Mercosul (`ABC1D23`). `Parse` lança `FormatException`. Expressão regular gerada em tempo de compilação (`[GeneratedRegex]`), sem custo de interpretação em tempo de execução |
| `InfractionNotice` | Identidade do auto de infração: `IssuingAuthority` (1–10) + `NoticeNumber` (1–20), `[A-Z0-9]` após `Trim` e maiúsculas (R1); é a chave de duplicidade do Step 1 (R4) | `sealed record` com construtor privado; criação só por `TryCreate`, de modo que não existe instância inválida |
| `Severity` | Gravidade: `Light`, `Medium`, `Serious`, `VerySerious` (leve, média, grave, gravíssima) | `enum` |
| `SeverityPolicy` | Pontos e valor-base por gravidade, tabela do CTB arts. 258 e 259 (R5) | `switch` exaustivo; gravidade indefinida lança `ArgumentOutOfRangeException`. A tabela fica no domínio; `infraction_type` guarda só gravidade e multiplicador |
| `InfractionType` | Tipo de infração: código `NNNN-N`, descrição, gravidade, multiplicador ∈ {1, 2, 3, 5, 10, 20}; `Points` pela gravidade, `Amount = valor-base × multiplicador` (R5) | `Create` valida todos os argumentos e lança `ArgumentException` (ou derivada); valores em `decimal`, sem arredondamento (todos os produtos são exatos ao centavo) |

Decisões locais:
- **Código da infração validado em `InfractionType.Create`.** O formato `NNNN-N` vem do R1; validá-lo na criação do dado de referência impede que um `infraction_type` mal formado entre no banco pelo gerador (M2).
- **"Trim" inclui tabulação e quebra de linha** (`string.Trim()`), não só espaços. Caso coberto por teste (`"\tABC1234\r\n"` → `ABC1234`).
- **Pontos não dependem do multiplicador**; só o valor é multiplicado (R5).

Testes: 96 testes unitários em `tests/Fines.Domain.Tests/Unit/` (`LicensePlateTests`, `InfractionNoticeTests`, `SeverityPolicyTests`, `InfractionTypeTests`), incluindo as 24 combinações gravidade × multiplicador permitido e 5 multiplicadores inválidos. Contagem medida com o comando da seção 6.1: `total: 97, failed: 0` (os 97 incluem o teste A-01 de `Architecture.Tests`).

Correção pós-revisão (commit `cb8caa5`): as três expressões regulares passaram a terminar em `\z` em vez de `$`. Em .NET, `$` também casa antes de um `\n` final, e por isso `InfractionType.Create("7455-0\n", ...)` era aceito; o defeito foi apontado na revisão do Tech Lead. `LicensePlate` e `InfractionNotice` não eram afetados, porque aplicam `Trim` antes da validação, mas usam a mesma âncora por consistência. Teste de regressão: caso `"7455-0\n"` em `InfractionTypeTests.Create_rejects_code_not_in_NNNN_N_format`, que falhou antes da correção (`No exception was thrown`) e passou depois.

#### 3.1.2 Prazo e entidade `Fine` (M1-SD-03, commit `4f4a82e`)

| Tipo | O que faz | Como foi implementado |
|---|---|---|
| Enums de desfecho | `CaptureOutcome`, `VehicleIdentificationOutcome`, `DriverIdentificationOutcome`, `ClassificationOutcome`, `DeadlineCheckOutcome`, `RoutingDecision` | Um arquivo (`StepOutcomes.cs`). Os nomes dos membros fazem parte do contrato de mensagem (`StepResult.Outcome`, EQ3) |
| `DeadlinePolicy` | Prazo de indicação do condutor (R6): `deadline = notifiedAt + 30 dias`; `remaining = deadline − deliveredAt`; `Expired` se `remaining ≤ 0`, `NearDeadline` se `remaining ≤ 5 dias`, senão `WithinDeadline` | Função pura sobre dois `DateTimeOffset`; a aritmética de `DateTimeOffset` compara instantes, então o fuso de cada valor não altera o resultado (testado) |
| `Fine` | Entidade da multa: guarda os dados do payload e o desfecho de cada step; um método por step decide o desfecho (R4–R8) e impõe a ordem (R11) | Construtor privado; criação só por `Fine.Receive`; estado de steps só com `private set`. Cada método de step: (1) recusa reentrada (`InvalidOperationException` se o step já foi decidido ou a multa já foi roteada); (2) exige que o step anterior tenha tido o desfecho de continuidade (`Registered`, `Identified`, `Identified`, `Classified`); (3) decide e grava o desfecho. `Route` lê só os desfechos gravados na própria multa (R8), nunca o conteúdo de mensagem |

Decisões locais (enviadas ao Tech Lead para confirmação junto com o pedido de revisão):
- **Invariantes em `Fine.Receive`:** `Id` diferente de `Guid.Empty`, `notice` não nulo, placa diferente de `default(LicensePlate)` (pedido do Tech Lead na revisão da SD-02), código de infração e local não vazios e `occurredAt ≤ notifiedAt ≤ deliveredAt` (R1). A violação lança `ArgumentException`: dado aceito por `/intake` nunca a dispara, então ela indica defeito, não desfecho de negócio (R2).
- **`IdentifyDriver(rentalId, driverId)`:** locação com condutor resulta em `Identified`. Sem locação, ou locação sem condutor no User Service, resulta em `NoActiveRental` (R7). No segundo caso o `RentalId` é guardado para ajudar a revisão manual. Condutor sem locação é combinação impossível e lança `ArgumentException`. `Guid.Empty` como id também lança, porque "nenhum" é representado por `null`.
- **`Classify(type)`** exige `type.Code == fine.InfractionCode` (comparação ordinal) e grava `Severity`, `Points` e `Amount` do tipo.
- **Nomes das propriedades de desfecho iguais aos nomes dos enums** (`fine.CaptureOutcome` etc.). Dentro de `Fine.cs` os enums são referenciados por aliases (`using CaptureResult = Fines.Domain.CaptureOutcome;` etc.). Sem eles, `CaptureOutcome.Registered` seria resolvido como acesso à propriedade anulável e não compilaria: a regra "Color Color" do C# não se aplica a `Nullable<T>`.

Testes: `DeadlinePolicyTests` (8; fronteiras do R6: exatamente 5 dias, 5 dias + 1 tick, 1 tick, 0, −1 tick, entrega no instante da notificação, fusos diferentes) e `FineTests` (52; cada método, cada desfecho, todas as linhas da tabela R8, chamadas fora de ordem e reentrada em step já decidido). Contagem medida com o script da seção 6.1 em `cb8caa5`: `total: 158, failed: 0` (157 do domínio + A-01).

### 3.2 Steps (`Fines.Application/Steps`)

**Garantia de mesma implementação nas três estratégias.** Os seis handlers, o despachante, a tabela de transição e as portas ficam em `Fines.Application` e `BuildingBlocks`. Nenhum desses tipos conhece a estratégia. E1, E2 e E3 diferem só na implementação de `IPipelineCoordinator` e nos consumidores, escolhidos na composição (M3/M4).

#### 3.2.1 Tipos do pipeline (M1-SD-04, commits `9bc0d68` e `46461c1`)

| Tipo | O que faz | Como foi implementado |
|---|---|---|
| `PipelineStep` | Os seis steps, numerados de 1 a 6 | `enum` com valores explícitos |
| `StepResult(Step, Outcome)` | Resultado de um step. `Outcome` é o nome do membro do enum de desfecho: é o valor gravado em `processing_history.outcome` e transportado nas mensagens (EQ3) | `readonly record struct`. `From<TOutcome>(step, outcome)` confere se o tipo do enum é o do step e se o valor está definido; caso contrário lança `ArgumentException` |
| `StepTransition.Next` | Tabela de transição do R10 (`null` = fim do pipeline) | Um único `switch` sobre `(step, outcome)`. Os nomes dos desfechos vêm de `nameof(...)` dos enums do domínio, de modo que renomear um membro quebra o build em vez de cair no ramo de erro (ajuste pedido na revisão, `46461c1`). Par desconhecido lança `ArgumentException`. É a mesma tabela para os orquestradores de E1 e E2 e para os consumidores de E3 |
| `IPipelineCoordinator`, `IStepExecutor` | Interfaces; implementações no M3 | O parâmetro de `IStepExecutor.ExecuteAsync` chama-se `pipelineStep`, porque `Step` é palavra reservada do VB e o analisador CA1716 (warning como erro) recusa o nome `step` |

Testes: `StepResultTests` e `StepTransitionTests` em `tests/Fines.Application.Tests/Pipeline/`. A tabela esperada está escrita no teste de forma independente da implementação. Um teste adicional confere que essa tabela cobre todos os membros de todos os enums de desfecho, para que um desfecho novo sem transição seja detectado.

#### 3.2.2 Portas (M1-SD-05, commit `dfc7dc2`)

Somente interfaces, todas assíncronas com `CancellationToken`. As assinaturas foram aceitas pelo Tech Lead na revisão.

| Porta | Métodos | Observação |
|---|---|---|
| `IFineRepository` | `GetAsync`, `ExistsEarlierWithSameNoticeAsync` (R4), `MarkCompletedAsync` (R9) | Não há método `Update`: as alterações na entidade são persistidas por `IUnitOfWork.CommitAsync` (rastreamento de mudanças do EF Core, M3). `GetAsync` de multa inexistente é defeito (`InvalidOperationException`) |
| `IInfractionTypeRepository` | `FindAsync(code)` | Retorna `null` se o código não existe |
| `IUnitOfWork` | `CommitAsync` | Transação do handler |
| `IVehicleClient`, `IRentalClient`, `IUserClient` | `FindByPlateAsync`, `GetActiveRentalAsync(vehicleId, at)`, `FindDriverAsync` | HTTP via ALB nas três estratégias (ADR 0004). DTOs como `record` |
| `IEventPublisher` | `PublishAsync(OutgoingMessage)` | Grava no outbox, na transação corrente (sem dual write). O `messageId` estável e o `occurredAt` (`clock_timestamp()`) são atribuídos pelo outbox na inserção, nunca pelo consumidor nem por `DateTime.UtcNow`. Não é usado em E1 |

#### 3.2.3 Despachante e decorators (M1-SD-01, commit `214eca3`)

| Tipo | O que faz | Como foi implementado |
|---|---|---|
| `ICommand<TResult>`, `ICommandHandler<,>`, `ICommandDispatcher` | Contratos de comando (SENIOR_DEVELOPER.md §4.1) | — |
| `CommandDispatcher` | Envia o comando ao handler decorado, resolvido no escopo de DI corrente | Registro explícito: `AddCommandHandler<TCommand, TResult, THandler>()` cria, com os tipos genéricos conhecidos em tempo de compilação, uma rota por comando. O despachante monta um `FrozenDictionary` por tipo de comando; o despacho é uma busca no dicionário, sem reflexão e sem varredura de assemblies. Dois handlers para o mesmo comando lançam erro ao construir o despachante; comando sem handler lança `InvalidOperationException` |
| `LoggingCommandHandlerDecorator` | Decorator externo: registra início, fim e falha, somente em nível `Debug` | `[LoggerMessage]` (gerador de código), que já verifica `IsEnabled` antes de formatar. Com nível `Information` ou superior, como nas execuções medidas, não há custo de formatação no caminho crítico, igualmente em E1, E2 e E3 |
| `ValidationCommandHandlerDecorator` | Roda todos os `IValidator<TCommand>` registrados; em qualquer falha lança `FluentValidation.ValidationException` com todas as falhas e não chama o handler | Ordem de composição: Logging → Validation → handler (testada) |
| `JsonDefaults.Options` | A única instância de `JsonSerializerOptions` do sistema (EQ3) | Padrão `Web` (camelCase), sem indentação, enums como texto (números rejeitados), instância somente leitura (`MakeReadOnly`) |

Pacotes adicionados: `FluentValidation` 12.2.0 (Apache-2.0), `Microsoft.Extensions.DependencyInjection.Abstractions` e `Microsoft.Extensions.Logging.Abstractions` 10.0.15 (MIT), e `Microsoft.Extensions.DependencyInjection` 10.0.15 (MIT, só nos testes). A versão 10.0.15 é a mesma do runtime do SDK 10.0.404. Os testes do despachante ficam em `tests/Fines.Application.Tests/BuildingBlocks/`, para não criar um projeto de teste novo nem alterar a solução, que é arquivo do Tech Lead.

#### 3.2.4 Decisão sobre o Step 1 (Tech Lead, 2026-11-27; implementação na M1-SD-06)

O R2 exige que o Step 1 rode o `FineIntakeValidator` pelo decorator de validação, mas um comando que só tem `FineId` não tem o que validar. Decisão (opção A proposta pelo Desenvolvedor Sênior):
- Steps 2 a 6 mantêm `XxxCommand(Guid FineId)`. O Step 1 usa `CaptureCommand(Guid FineId, FineIntake Intake)`.
- O `StepExecutor` compartilhado monta o comando do Step 1 lendo o payload bruto por uma porta nova, `IFineIntakeReader.GetAsync(fineId)`. A leitura acontece dentro da transação cronometrada do step, pelo mesmo caminho nas três estratégias.
- O decorator valida `command.Intake`. O handler constrói os value objects, chama `Fine.Receive`, `ExistsEarlierWithSameNoticeAsync` e `Capture`, e persiste com `IFineRepository.Register(fine)`.
- O `FineIntakeValidator` é síncrono e verifica só formato. Ele é o mesmo em `/intake` e no Step 1, de modo que `/intake` não lê o banco antes de gravar `received_at`.
- A existência do código de infração é verificada no handler do `Capture` com `IInfractionTypeRepository.FindAsync`. `null` é defeito (`InvalidOperationException`; E1 registra no log, E2/E3 mandam a mensagem para a DLQ), porque a carga e os dados de referência vêm da mesma semente.

#### 3.2.5 Os seis steps (M1-SD-06, commits `3ff8f4a`, `917eb84` e `881ca84`)

Cada step fica em `Fines.Application/Steps/<Step>/`, com `XxxCommand`, `XxxCommandValidator` e `XxxCommandHandler`. Todo handler segue o mesmo roteiro: carrega a multa, chama o método da entidade que decide o desfecho, confirma pela `IUnitOfWork` (uma transação por step) e devolve `StepResult.From(step, desfecho)`. Nenhum handler valida à mão nem escreve em `processing_history`; esse histórico é do `StepExecutor` (M3).

| Step | Command | O que o handler faz | Desfechos |
|---|---|---|---|
| 1 `Capture` | `CaptureCommand(FineId, FineIntake Intake)` | Constrói os value objects a partir do payload já validado; verifica se o código de infração existe (ausente = defeito); `Fine.Receive`; consulta duplicidade (R4); `fine.Capture`; `IFineRepository.Register(fine)` | `Registered`, `Duplicate` |
| 2 `VehicleIdentification` | `VehicleIdentificationCommand(FineId)` | Busca a placa no Vehicle Service (HTTP); `fine.IdentifyVehicle` | `Identified`, `NotInFleet` |
| 3 `DriverIdentification` | `DriverIdentificationCommand(FineId)` | Busca a locação ativa em `OccurredAt` no Rental Service; **só se houver locação**, busca o condutor no User Service; `fine.IdentifyDriver` | `Identified`, `NoActiveRental` |
| 4 `Classification` | `ClassificationCommand(FineId)` | Lê o tipo de infração (ausente = defeito); `fine.Classify` | `Classified` |
| 5 `DeadlineCheck` | `DeadlineCheckCommand(FineId)` | `fine.CheckDeadline` (prazo calculado em `DeliveredAt`, R6) | `WithinDeadline`, `NearDeadline`, `Expired` |
| 6 `Routing` | `RoutingCommand(FineId)` | `fine.Route` (lê só o estado gravado, R8); `MarkCompletedAsync` (`completed_at = clock_timestamp()`, R9) na mesma transação | `DriverNomination`, `Billing`, `ManualReview` |

Decisões locais:
- **Validação.** O `FineIntakeValidator` (R1, R3) delega os formatos ao domínio. Para isso foram adicionados três métodos públicos ao domínio, sem mudar nada existente: `InfractionNotice.IsValidIssuingAuthority`, `InfractionNotice.IsValidNoticeNumber` e `InfractionType.IsValidCode`. Assim cada regra de formato existe num único lugar; `TryCreate` e `Create` usam os mesmos métodos. Os validadores dos steps 2 a 6 derivam de `FineStepCommandValidator<T>` (id não vazio). O `CaptureCommandValidator` aplica o `FineIntakeValidator` sobre `command.Intake`.
- **Composição.** `AddPipelineSteps()` registra o despachante, os seis handlers e os validadores. Os validadores são singletons, porque não têm estado. A composição de cada estratégia (M3/M4) chama esse mesmo método, uma vez, em E1, E2 e E3.
- **Chamadas HTTP por multa.** O Step 3 não chama o User Service quando não há locação ativa. No caminho completo continuam sendo 3 chamadas HTTP por multa, como em TECH_LEAD.md §3. Nas multas sem locação são 2; nas `NotInFleet`, 1; nas `Duplicate`, nenhuma. A regra é a mesma nas três estratégias.

Testes (`tests/Fines.Application.Tests/Steps/`): `FineIntakeValidatorTests` (cada regra do R1), `StepHandlerTests` (cada desfecho de cada step, com fakes em memória, mais os caminhos de defeito) e `PipelineStepsRegistrationTests` (o caminho completo pelos seis steps através do despachante e dos decorators; payload inválido barrado pelo decorator sem persistir nada; id vazio rejeitado nos seis comandos).

Casos acrescentados na revisão do QA (commit `0d4e380`): instantes em fusos diferentes (uma hora antes em outro fuso falha; instante posterior com leitura de relógio local menor passa) e paridade entre validador e domínio (todo payload aceito pelo `FineIntakeValidator` constrói uma `Fine` sem exceção, o que protege o caminho de defeito do `CaptureCommandHandler` contra divergência). Os dois fixam comportamento existente e passaram na primeira execução. Total após o acréscimo: 495 testes, 0 falhas (script da seção 6.1).

O teste `Capture_called_without_the_validation_decorator_on_invalid_notice_is_a_defect` cobre um ramo defensivo que já existia, por isso passou de primeira. Para mostrar que ele detecta o defeito, fiz uma mutação temporária: o handler passou a ignorar o número do aviso. Com a mutação, esse teste e outros 3 falharam; depois o código foi restaurado.

#### 3.2.6 Cobertura e higiene dos testes (M1-SD-07)

O `--ignore-exit-code 8` já não aparece em nenhum `.csproj`. Foi removido de `Fines.Domain.Tests` em `6f9ef1d` e de `Fines.Application.Tests` em `9bc0d68`.

Cobertura medida em clone limpo de `0f2c597` na WSL (antes do último rebase, sobre `19d0109`, que só trouxe documentação do ADR 0012; o código é o mesmo de `881ca84`), com o comando da seção 5.4:

```
dotnet test -c Release --no-build --results-directory TestResults --coverlet --coverlet-output-format cobertura --coverlet-include "[Fines.*]*" --coverlet-include "[BuildingBlocks]*" --coverlet-exclude "[*.Tests]*" && dotnet tool restore && dotnet reportgenerator -reports:"TestResults/**/coverage*.cobertura*.xml" -targetdir:coverage-report -reporttypes:"TextSummary"
```

| Medida | Resultado | Meta do M1 (`docs/tasks/M1.md`) |
|---|---|---|
| Testes | 482 de 482 aprovados | todos verdes |
| Ramos, total | 100% (148 de 148) | 100% nos tipos de regra do domínio e em `StepTransition` |
| Linhas, total | 98,9% (376 de 380) | ≥ 90% em `Fines.Domain` e `Fines.Application/Steps` |
| `Fines.Domain` | 100% de linhas (`DeadlinePolicy`, `Fine`, `InfractionNotice`, `InfractionType`, `LicensePlate`, `SeverityPolicy`) | — |
| `Fines.Application` | 100% de linhas (inclui `StepResult`, `StepTransition` e os seis handlers) | — |
| `BuildingBlocks` | 100% de linhas | — |
| `Fines.Api` | 0% (as 4 linhas de `Program.cs`, fora do escopo do M1) | — |

### 3.3 Coordenadores E1/E2/E3

#### 3.3.1 Partes comuns e E1 (fatia 2 do v0, commit `adf7d68`)

**`StepExecutor`** (`Fines.Infrastructure/Coordination`) executa um step de uma multa. É o mesmo componente em E1, E2 e E3, e é o único que escreve em `processing_history` e em `fine.completed_at`. Cada execução usa uma transação e um escopo de DI próprios:
1. Insere a linha do histórico com `started_at = clock_timestamp()` e `ON CONFLICT (fine_id, step) DO NOTHING`. Se o step já terminou, devolve o resultado gravado e não roda mais nada. Essa é a idempotência da E1 (EQ4), e em E2/E3 serve de proteção extra contra reentrega.
2. Monta o comando do step e o envia pelo despachante, que passa pelo decorator de validação, pelo handler e pela unit of work. O comando do Step 1 traz o payload bruto, lido do banco dentro da janela medida.
3. Grava `outcome` (nome do membro do enum) e `finished_at = clock_timestamp()`. No Step 6, um único comando SQL (uma CTE) fecha o histórico e grava `fine.completed_at` com o mesmo valor de `clock_timestamp()`, de modo que `completed_at = finished_at(6)` exatamente (ADR 0013 §1). O `MarkCompletedAsync` saiu da porta, e o handler de Routing só decide o encaminhamento.

Qualquer exceção desfaz a transação: um step que falha não deixa linha de histórico nem colunas preenchidas (ADR 0015 §4).

**`OrchestrationState.RecordAsync`** é o único caminho de código que escreve em `orchestration_state`, com um *upsert* de último step, último desfecho e próximo step. A E1 o usa depois de cada step, numa transação própria. Na fatia 3, a E2 vai usá-lo dentro da transação do consumidor de respostas. A E3 não tem estado central.

**E1 — `SyncOrchestrator`:**
- `StartAsync` só escreve o id da multa num `Channel<Guid>` limitado. O limite padrão é 100 000 (`Pipeline:ChannelCapacity`), grande o bastante para nunca bloquear o `/intake` nas cargas previstas; assim a E1 não ganha uma contrapressão que E2/E3 não têm.
- N workers (`Pipeline:Concurrency`, o mesmo N das filas de E2/E3, EQ2) executam cada multa: `StepExecutor`, depois `StepTransition.Next` (a única tabela de transição) e depois `OrchestrationState`, até o fim.
- Uma multa com defeito é registrada em nível Error e o worker segue para a próxima (ADR 0015 §4). Não há log por mensagem em nível Information.

**Composição.** `STRATEGY` só é lido em `Fines.Api/Composition/CoordinationComposition` (A-03). Todo o resto (persistência, os seis steps, os clientes HTTP, o `StepExecutor`) é registrado da mesma forma nas três estratégias. `E2`/`E3` falham na inicialização até a fatia 3. O serviço não sobe sem `STRATEGY` válido, `Pipeline:Concurrency` > 0 e as strings de conexão; uma string vazia conta como ausente, defeito que o teste de composição encontrou.

**`POST /intake`** (ADR 0015 §1):
- corpo que não é objeto JSON → 400, sem gravar nada;
- caso contrário, um insert com `received_at = clock_timestamp()`, o payload bruto (`jsonb`) e a chave de duplicidade normalizada ou NULL; em seguida `StartAsync` e a resposta 202 `{ "fineId" }` (contrato 1 do V0.md).

**Teste de arquitetura do ADR 0012, item 3.** Fora de `StepTransition.cs`, nenhum arquivo em `src/` pode citar `PipelineStep` junto com um membro de enum de desfecho ou com o nome de um desfecho entre aspas. Há um caso de violação plantada e uma verificação de que a regra falha quando a tabela não existe. Os arquivos são novos no `Architecture.Tests` (`Rules/SingleTransitionTableRules.cs`, `SingleTransitionTableTests.cs`); nenhum arquivo do QA foi alterado.

Testes de integração (`tests/Fines.IntegrationTests`, novo): PostgreSQL real (`postgres:17.11`), os três serviços auxiliares e dois hosts do Fine Service com `STRATEGY=E1`, todos em processo, com dados do `datagen` (semente 11, 1 100 multas, variante `mixed:0.5`).
- **Carga inteira pelo `/intake`:**
  - cada multa segue o caminho da sua classe, step a step;
  - a V-03 vale para todas, sem NULLs, com `completed_at = finished_at(6)`;
  - o `orchestration_state` termina em `last_step = 6`, `next_step IS NULL`;
  - as chamadas HTTP por rota batem com os caminhos (ADR 0013 §3).
- **No nível do step:**
  - o histórico grava o step como inteiro e o desfecho como nome;
  - reexecutar um step concluído não muda nada;
  - a duplicata processada antes do original, com grafia diferente, continua sendo `Duplicate`;
  - um payload inválido não produz efeitos, e na E1 isso é registrado em nível Error;
  - o `/intake` responde 400 ou 202 conforme o contrato.

#### 3.3.2 E2 e E3 (fatia 3b do v0, commit `9a85982`)

**O que fazem.**
- **E2, orquestração assíncrona:** um orquestrador envia um comando por step pela mensageria e reage à resposta.
- **E3, coreografia:** não há orquestrador; cada step reage ao evento do step anterior e publica o seu.

**Garantia de mesma implementação.** E2 e E3 usam exatamente as mesmas peças da fatia 3a: envelope, filas definidas por um único script, `MessagingOptions`, `OutboxPublisher` e `SqsConsumer`. E as três estratégias usam o mesmo `StepExecutor`, os mesmos handlers dos steps e o mesmo `StepTransition`. O que muda entre elas é só o que acontece **em volta** do step:

| | E1 | E2 | E3 |
|---|---|---|---|
| Início (`StartAsync`) | id da multa no canal | `orchestration_state` (início) + `Command.Step1` no outbox, numa transação | `Event.FineReceived` no outbox |
| Quem dispara o step N | o worker, por chamada de método | mensagem na fila `cmd-step-N` | mensagem na fila `evt-step-N` (roteada pelas regras do EventBridge) |
| Na transação do step | o step | inbox → step → `Response.StepN` no outbox | inbox → step → evento escolhido pelo `StepTransition` no outbox |
| Próximo step decidido por | `StepTransition.Next` no worker | `StepTransition.Next` no consumidor de respostas, que grava o `orchestration_state` (mesmo código da E1) e publica `Command.Step{próximo}` | `ChoreographyEvents.Next`, que usa `StepTransition.Next`: `Event.StepNCompleted` se o próximo é N+1, `Event.EarlyTermination` se pula para o Routing, nada depois do Routing |
| Estado central | `orchestration_state` | `orchestration_state` | nenhum |

**Decisões locais:**
- **Ganchos do `StepExecutor` (`StepHooks`).** O inbox, antes, e as mensagens de saída, depois, rodam dentro da transação do próprio step. Assim, inbox, efeito e outbox são gravados juntos ou não são gravados (SENIOR_DEVELOPER.md §4.6). A E1 usa `StepHooks.None`: o mesmo caminho de código, sem ganchos.
- **Cada consumidor sabe qual step executa pela fila que lê** (`cmd-step-N`, `evt-step-N`), por meio de uma fábrica de handler por fila. Na E3, isso mantém a ordem dos steps só nas regras do EventBridge, sem nenhum código que traduza tipo de evento em step.
- **`orchestration_state.last_step`/`last_outcome` passaram a aceitar NULL** (migration `OrchestrationStart`), para o início da E2, quando nenhum step rodou ainda.

Testes (`tests/Fines.IntegrationTests`, LocalStack + PostgreSQL + serviços auxiliares em processo): a mesma carga do `datagen` (semente 13, 150 multas, com `Expired`) passa pela E2 e depois pela E3.
- **Localmente**, `E2E3RunTests`, 10/10, no contêiner do SDK com `CI=true`:
  - caminhos por classe;
  - V-03 com `completed_at = finished_at(6)`;
  - publicações e entregas por multa iguais a 2 × steps (E2) e 1 × steps (E3), ADR 0013 §3;
  - `orchestration_state` só na E2;
  - chamadas HTTP por rota;
  - filas e DLQs vazias ao fim.
- **No CI**, `E2E3BehaviourTests`, cujos testes de DLQ levam minutos por causa do timeout de visibilidade de 30 s:
  - duplicata com grafia diferente (4 mensagens na E2, 2 na E3);
  - reentrega descartada pelo inbox, sem efeitos;
  - multa inválida na DLQ depois de 3 recebimentos, sem efeitos (critério M4 do ADR 0015).

### 3.4 Outbox/Inbox e mensageria (fatia 3a do v0, commits `c614ef8`, `2d3278e` e `b3f94d2`)

**O que faz.** Fornece a infraestrutura de mensageria comum a E2 e E3: o envelope, a topologia de filas, o outbox, o inbox, o publicador para o EventBridge e o consumidor SQS. A E1 não registra nada disso: as tabelas existem, mas o outbox e o inbox ficam vazios, como pede o contrato 3 do V0.md.

**Garantia de mesma implementação em E2 e E3** (EQ3, EQ5, EQ6). Há um único envelope, uma única definição de filas, um único `MessagingOptions` e um único consumidor genérico. A fatia 3b usa essas mesmas peças nas duas estratégias.

| Peça | Como foi implementada |
|---|---|
| Contrato (`Fines.Application/Messaging`) | `MessageEnvelope { messageId, fineId, type, step, outcome, occurredAt, payload }`, serializado com `JsonDefaults.Options` e lido do `detail` do evento que o EventBridge entrega ao SQS. `MessageTypes` define a `source` `fine-service` e os `detail-type`: `Command.StepN`, `Response.StepN`, `Event.FineReceived`, `Event.StepNCompleted`, `Event.EarlyTermination` |
| Topologia (`infra/localstack/init/ready.d/10-messaging.sh`) | Hook `READY` do LocalStack e **única definição de filas** até o Terraform (M5). Cria o barramento `fines-bus` e 13 filas (`cmd-step-1..6`, `orchestrator-responses`, `evt-step-1..6`), cada uma com sua DLQ. Os atributos vêm de **um único bloco** (visibilidade 30 s, espera de recebimento 20 s, `maxReceiveCount` 3). As regras filtram por `detail-type` e `source`. A ordem da E3 fica nas regras: `Event.FineReceived` → `evt-step-1`, `Event.StepNCompleted` → `evt-step-(N+1)`, `Event.EarlyTermination` → `evt-step-6` |
| `outbox` | `id` (que é o `message_id` de ponta a ponta), `fine_id` indexado, `detail_type`, `payload jsonb` com `{step, outcome}`, `created_at = clock_timestamp()` (vira o `occurredAt`) e `published_at`; índice parcial para a consulta de publicação. `OutboxEventPublisher` (a porta `IEventPublisher`) só adiciona a linha ao `DbContext` de quem publica, de modo que ela é gravada junto com o efeito (sem *dual write*). O id é gerado pelo produtor |
| `OutboxPublisher` | A cada `Outbox:PollingInterval` (10 ms), lê até 10 linhas não publicadas com `FOR UPDATE SKIP LOCKED`, envia tudo num único `PutEvents` e marca `published_at` das entradas aceitas, na mesma transação. Um lote cheio é seguido imediatamente pelo próximo. Uma rodada com falha é registrada em nível Error e repetida |
| `inbox` | `message_id` (PK), `fine_id` indexado, `received_at`. `Inbox.TryAcceptAsync` faz `INSERT ... ON CONFLICT DO NOTHING` na transação de quem consome; `false` significa reentrega, que é confirmada e descartada |
| `SqsConsumer<THandler>` | O mesmo para todas as filas: long polling de 20 s, lotes de 10, no máximo N mensagens tratadas ao mesmo tempo (`SemaphoreSlim`, com N = `Pipeline:Concurrency`, o mesmo N da E1, EQ2). Cada mensagem é tratada num escopo de DI próprio, e as tratadas são apagadas com `DeleteMessageBatch` depois do commit. Uma mensagem que falha não é apagada: volta depois do timeout de visibilidade e vai para a DLQ após 3 recebimentos |
| Clientes AWS | `new AmazonEventBridgeClient()` / `new AmazonSQSClient()`, configurados só pelo ambiente: `AWS_REGION`, credenciais e, no cenário A, `AWS_ENDPOINT_URL` (A-04) |

Testes (`tests/Fines.IntegrationTests`), contra `localstack/localstack:2026.10.7` e `postgres:17.11` reais. O token vem só do ambiente; no CI, do secret `LOCALSTACK_AUTH_TOKEN`.
- **Topologia:** atributos e DLQ de cada uma das 13 filas; cada um dos 19 `detail-type` chega à fila certa; evento de outra `source` não é roteado (33 testes).
- **Componentes:**
  - o outbox publica 23 mensagens com `messageId` igual ao id da linha e `occurredAt` igual ao `created_at`, e marca `published_at`;
  - o resultado do step viaja no envelope;
  - o inbox aceita cada mensagem uma única vez;
  - o consumidor trata 15 mensagens uma vez cada, com no máximo N = 3 em paralelo, e apaga todas;
  - uma mensagem que falha não é apagada.
- O critério do ADR 0015 para o M4 (mensagem inválida na DLQ após 3 recebimentos) depende dos handlers de E2/E3 e fica para a fatia 3b.

### 3.5 Serviços auxiliares (Vehicle, Rental, User)

Fatia 1 do v0 (`docs/tasks/V0.md`), branch `feat/m2-aux-services`, commits `757d482`, `05fd51f` e `3c67ea3`.

**O que fazem.** São três serviços de leitura sobre dados de referência, cada um com o próprio banco PostgreSQL (ADR 0005): `vehicle_service_db`, `rental_service_db` e `user_service_db`. Atendem às consultas HTTP dos steps 2 e 3, que são iguais nas três estratégias (ADR 0004).

**Como foram implementados.** Cada serviço é uma fatia enxuta, com `<Ns>.Domain` (só a entidade, sem referências) e `<Ns>.Api` (ASP.NET Core Minimal API com EF Core 10.0.15 e o provider Npgsql 10.0.4). Não há camada Application, porque não há regra de negócio além da consulta.

| Serviço | Tabela | Endpoint | Resposta |
|---|---|---|---|
| Vehicle | `vehicle(id, plate)`, índice único em `plate` | `GET /vehicles?plate={normalizada}` | 200 `{id, plate}`, 404, ou 400 sem placa |
| Rental | `rental(id, vehicle_id, driver_id, start_at, end_at)`, índice `(vehicle_id, start_at, end_at)`, `btree_gist` e restrição `rental_no_overlap` (ADR 0014) | `GET /rentals/active?vehicleId=&at=` | 200 `{id, vehicleId, driverId, startAt, endAt}`, 404, ou 400 com parâmetro ausente ou inválido |
| User | `driver(id, name)` | `GET /drivers/{id}` | 200 `{id, name}` ou 404 |

- **Regra R7 no SQL.** A consulta faz `start_at <= @at AND (end_at IS NULL OR @at < end_at) ORDER BY start_at DESC, id LIMIT 1`. O `at` precisa trazer o fuso explícito (`Z` ou `±hh:mm`); sem fuso o instante seria ambíguo, e a requisição recebe 400. A comparação é feita em UTC.
- **Leitura.** `AsNoTracking`, sem cache, corpo serializado com a instância única `JsonDefaults.Options` (EQ3), sempre a mesma em E1, E2 e E3.
- **Migrations** geradas pelo `dotnet ef` 10.0.15, fixado como ferramenta local em `.config/dotnet-tools.json`. A única parte escrita à mão é a restrição `EXCLUDE` do ADR 0014 na migration do Rental. As pastas `Persistence/Migrations` estão marcadas como `generated_code` no `.editorconfig`, porque o código gerado não segue as regras de estilo e não deve ser editado.
- **Configuração.** Cada serviço tem uma chave própria de string de conexão (`VehicleServiceDb`, `RentalServiceDb`, `UserServiceDb`) e não sobe sem ela. `/health` verifica o próprio banco (503 quando ele está inacessível). As migrations só são aplicadas na inicialização com `Database:ApplyMigrationsOnStartup=true`, usado no Compose e nos testes; em produção (M5/M6) a aplicação será um passo do deploy.
- **Contador de requisições** (contrato do teste de equivalência, V0.md). O `BuildingBlocks.Web` é um projeto novo, separado do `BuildingBlocks` para que o `Fines.Application` não dependa do ASP.NET Core. Ele conta cada requisição que casa com um endpoint, pelo padrão de rota (ex.: `/drivers/{id:guid}`), inclusive quando o handler lança exceção. `/health` e `/internal/*` não são contados. A contagem fica em `GET /internal/request-counts` (`{ "<rota>": n }`). Implementação sem pacote novo: `ConcurrentDictionary` com `Interlocked.Increment`.

Testes (`tests/AuxiliaryServices.Tests`):
- **Modelo EF sem banco:** nomes de tabelas e colunas iguais aos do `datagen load` e ids nunca gerados pelo banco.
- **Host sem banco:** 503 em `/health`, falha de inicialização sem a string de conexão, validação de parâmetros antes de qualquer acesso ao banco, contagem por rota.
- **PostgreSQL real** (`postgres:17.11`, Testcontainers): migrations, `/health` 200 e a restrição de sobreposição (`23P01`, com back-to-back permitido). Os endpoints rodam sobre o esquema criado pela migration de cada serviço e dados carregados pelo próprio `datagen load`: caminho completo, sem locação, condutor ausente, fronteiras início/fim, independência do fuso e corpo camelCase exato.

### 3.6 Infraestrutura (persistência, mensageria, clientes HTTP, Terraform)

#### 3.6.1 Clientes HTTP dos serviços auxiliares (fatia 1, commit `4b61024`)

`VehicleClient`, `RentalClient` e `UserClient` (`Fines.Infrastructure/Clients`) implementam as portas do M1 como clientes tipados do `IHttpClientFactory`, registrados por `AddAuxiliaryServiceClients(configuration)`.

**Garantia de mesma implementação nas três estratégias.** Há um registro único, com a mesma configuração para os três clientes e para E1, E2 e E3:
- base URL de `Clients:<Serviço>:BaseUrl`, que é o ALB interno nos cenários A e B e cada serviço no Compose; a inicialização falha se faltar;
- timeout de 5 s;
- a mesma política de retry, `TransientRetryHandler`: até 2 novas tentativas após falha de conexão ou 502/503/504, com espera fixa de 100 ms. Ela fica configurada, mas não é exercitada no experimento. Foi escrita à mão em vez de usar `Microsoft.Extensions.Http.Resilience`, cujo pipeline padrão acrescentaria limitador de taxa, circuit breaker e timeouts próprios, comportamento que ninguém pediu.

Não há cache (SENIOR_DEVELOPER.md §4.9). 404 vira `null`; outros erros lançam `HttpRequestException`. Os corpos são lidos com `JsonDefaults.Options`, e o instante da consulta de locação vai no formato round-trip, com fuso.

Testes:
- **Contra os serviços reais**, hospedados em processo com PostgreSQL carregado pelo `datagen`, sem mocks dos serviços.
- **Sem Docker**, com um handler de rede roteirizado: mapeamento de status, caminhos e query strings das requisições, timeout e configuração.
- **Política de retry isolada.**

Requisito registrado para o M3 (Tech Lead, revisão da M1-SD-03): o EF Core precisa reidratar `Fine` com todos os desfechos gravados, e o Step 6 em E3 depende disso. A persistência deve usar um construtor ou mapeamento de campos que não passe pela validação de `Fine.Receive` mas preserve o estado exato, e a ida e volta deve ser coberta por teste de integração. **Atendido na fatia 2 (seção 3.6.2).**

#### 3.6.2 Persistência do Fine Service (fatia 2, commits `ed859e2` e `3517bb8`)

`fine_service_db` é gerenciado pelo `FinesDbContext`, com a migration `InitialCreate` gerada pelo `dotnet ef`.

| Tabela | Colunas principais | Observação |
|---|---|---|
| `fine` | `id`; `received_at` (padrão `clock_timestamp()`); `raw_payload jsonb`; `issuing_authority`/`notice_number` (chave normalizada ou NULL); colunas extraídas do payload; desfechos por nome de enum; `completed_at` | Índice `(issuing_authority, notice_number, received_at, id)` para a R4. As colunas extraídas aceitam NULL, porque a linha nasce no `/intake` antes da validação |
| `infraction_type` | `code`, `description`, `severity` (nome), `multiplier` | Carregada por `datagen load --target fine-reference` |
| `processing_history` | PK `(fine_id, step)`; `step int`; `outcome` (nome); `started_at`; `finished_at` | A PK é o `UNIQUE(fine_id, step)`, que serve de chave de idempotência (EQ4) |
| `orchestration_state` | `fine_id` (PK), `last_step`, `last_outcome`, `next_step` | E1 (e E2 na fatia 3) |

- **Reidratação exata.** O domínio ganhou `FineSnapshot`, com `fine.ToSnapshot()` e `Fine.Restore(snapshot)`. É uma adição de API pública que não quebra nada. `Restore` reconstrói a multa com todos os desfechos sem passar pelo `Receive`, e as invariantes de ordem continuam valendo para a multa restaurada. O `FineRepository` converte entre a linha e o snapshot, e a `UnitOfWork` aplica o estado das multas carregadas ou registradas antes do `SaveChanges`.
- **Instantes.** São gravados em UTC (o Npgsql exige isso para `timestamptz`). A comparação de `DateTimeOffset` é por instante, então a ida e volta preserva a igualdade.
- **A chave de duplicidade só é escrita pelo `/intake`**, normalizada por `InfractionNotice.TryCreate` ou NULL (ADR 0015 §2). O `Register` do Step 1 nunca a escreve (ADR 0013 §2), o que é testado com uma chave NULL que continua NULL depois do Step 1.
- **R4 em SQL.** `EXISTS` sobre a mesma chave, com comparação de linha `(received_at, id) < (me.received_at, me.id)`. Uma chave NULL nunca é "a multa anterior".
- **Leitura do payload para o Step 1** com `JsonDefaults.Options`. Um campo com tipo JSON errado lança `JsonException`, um defeito tratado como falha de validação (sem efeitos).

Testes: `tests/Fines.IntegrationTests/PersistenceTests.cs` (14 testes, em PostgreSQL real).

### 3.7 Gerador de dados (`tools/datagen`, M2-SD-04)

Commits `888fcf5`, `25dfab5`, `630bde0`, `e85dd63`, `ed96a49` e `53f0447`, no branch `feat/m2-datagen`. Tudo feito com TDD, conforme a especificação de `docs/tasks/M2.md`.

**O que faz.** `datagen generate` produz, a partir de uma semente e de parâmetros, os dados de referência (`vehicles.csv`, `drivers.csv`, `rentals.csv`, `infraction_types.csv`), a carga (`fines.jsonl`, um payload R1 por linha) e o `manifest.json`. `datagen load` carrega um CSV no banco do serviço dono dele.

**Garantia de mesma implementação nas três estratégias (EQ8).** E1, E2 e E3 recebem os mesmos arquivos byte a byte. A identidade de uma carga é o conjunto dos SHA-256 dos cinco arquivos de dados, nunca o do manifesto, que contém a versão do gerador (nota do Supervisor no M2.md). O gerador não conhece estratégia nenhuma.

| Parte | Como foi implementada |
|---|---|
| Aleatoriedade | `DeterministicRandom`: xoshiro256** com estado inicializado por SplitMix64. Não usa `System.Random`, porque a documentação não garante a mesma sequência entre versões do .NET. Um fluxo por arquivo: semente do fluxo = `seed XOR FNV-1a-64(nome do fluxo)`. Inteiros limitados sem viés de módulo; ids são GUIDs v4 gerados do fluxo, nunca `Guid.NewGuid()`. Testes com vetores de referência do SplitMix64 e do xoshiro256** e um valor de caracterização que fixa o esquema de derivação |
| Composição | `FineComposition`: frações `decimal` (exatas), que precisam ser não negativas e somar exatamente 1. Contagens pelo método do maior resto, com empate decidido pela ordem de `FineClass`. A variante `--no-rental-variant` (`no-rental`, `no-driver`, `mixed:<p>`) divide a contagem "sem locação" pela mesma regra |
| Locações | Sequenciais por veículo, sem sobreposição (ADR 0014), com intervalo de pelo menos 2 h entre elas; só a última de cada veículo pode ficar aberta. As locações dos casos `no-driver` são locações existentes reatribuídas a condutores que não estão em `drivers.csv` |
| Posicionamento por classe | Toda multa fica a pelo menos 1 h de cada fronteira de R6 (0 e o limiar de "prazo próximo") e de R7 (início e fim da locação). Caminho completo: dentro de uma locação com condutor existente. `NoRental`: num intervalo sem locação. `NoDriver`: numa locação órfã. `NotInFleet`: placa válida fora da frota. O prazo usa só `--nomination-period-days` e `--near-deadline-days`; a regra continua no `DeadlinePolicy` |
| Duplicatas | Posições sorteadas a partir de 1 000. Cada uma copia um original não duplicado pelo menos 1 000 linhas antes; uma em cada duas tem o par (autoridade, número) grafado de outro jeito, alternando minúsculas e espaços nas bordas. Os pares dos originais são únicos após a normalização |
| Arquivos | UTF-8 sem BOM, LF, cultura invariante, ordem fixa de colunas e campos, instantes `yyyy-MM-ddTHH:mm:sszzz` no fuso da data-base, segundos inteiros. Todo texto gerado é ASCII, para que os bytes não dependam de escape em CSV/JSON. Valor de CSV com separador lança exceção |
| Manifesto | Versão do gerador (`AssemblyInformationalVersion`, que inclui o commit quando compilado num repositório git), todos os parâmetros, contagens por classe e SHA-256 de cada arquivo de dados. O comando imprime `<sha256>  <arquivo>` (formato do `sha256sum`), inclusive o hash do manifesto |
| Carga | `LoadPlan` mapeia cada `--target` para arquivo, tabela e colunas: `vehicle`→`vehicle`, `rental`→`rental`, `user`→`driver`, `fine-reference`→`infraction_type`. `Loader` faz `TRUNCATE` e `COPY ... FROM STDIN (FORMAT csv, HEADER true)` numa única transação. `--in` é opcional e o padrão é o diretório atual, como na especificação |
| API em processo | `Generator.Generate(GeneratorOptions, string outDir)` devolve o `Manifest`; é usada pelos testes de aceitação do QA (`tests/Datagen.AcceptanceTests`, M2-QA-04) |

Decisões locais:
- **O datagen referencia o `Fines.Domain`** só para o enum `Severity`, de modo que todo tipo gerado é um `InfractionType` válido. O domínio não tem dependências (A-01).
- **O oráculo dos testes é o domínio real.** `LicensePlate`, `InfractionNotice`, `InfractionType` e `DeadlinePolicy` confirmam que cada multa gerada cai na classe pretendida com a regra de produção, não com uma cópia dela.
- **Teste de integração da carga** contra `postgres:17.11` (Testcontainers). A tabela `rental` do teste tem a restrição `EXCLUDE` do ADR 0014, então a carga das locações geradas comprova que não há sobreposição; outro teste mostra que uma sobreposição deliberada é rejeitada com `23P01`. No CI o teste nunca é pulado.

Medições (comandos e saídas registrados; WSL2 Ubuntu 26.04.1, build Release):
- Testes do projeto: 116/116 aprovados e 0 pulados, com os 7 de integração rodando contra PostgreSQL real, no contêiner do SDK da seção 6.1 com `CI=true`. Na WSL, sem Docker: 611/611 no total da solução, com os 7 de integração pulados.
- Tamanho padrão (`--seed 20261127 --fines 100000`, demais valores padrão): `/usr/bin/time` mostrou 1,10 s e 335 432 KB de RSS máximo na primeira execução, e 1,10 s e 338 112 KB na segunda. As duas execuções imprimiram exatamente os mesmos seis hashes (`diff` vazio). Contagens: 85 000 / 5 000 / 0 / 5 000 / 0 / 3 000 / 2 000 (WithinDeadline, NearDeadline, Expired, NoRental, NoDriver, NotInFleet, Duplicate).

### 3.8 Execução de equivalência (fatia 4 do v0)

**O que faz.** Passa a carga do v0 (`datagen`, semente 20261127, 2 000 multas, variante `mixed:0.5`) por E1, E2 e E3, cada uma num ambiente `docker-compose.dev.yml` limpo, e aplica os critérios de aceite do v0.

**Divisão do trabalho.** O oráculo é do QA (branch `test/v0-equivalence`, `ce8e6d7`, mesclado **sem alterações**): o comparador (desfechos, encaminhamento, conjunto de steps, mensagens por multa, V-03), a verificação de chamadas HTTP, os caminhos esperados vindos do classificador independente do QA, o driver de carga, a sonda de drenagem e o leitor de snapshot. O Desenvolvedor Sênior acrescentou só o controle do ambiente:
- `Harness/ComposeEnvironment.cs`: `down -v` e `up --build --wait` com `STRATEGY` por execução, e espera do `/health` dos quatro serviços;
- `Harness/SqsQueueProbe.cs`: profundidade de cada fila e DLQ, usada pela sonda de drenagem do QA;
- `EquivalenceRunTests.cs`: o fluxo por estratégia (ambiente limpo → `datagen load` nos 4 bancos → carga → drenagem em até 240 s → contagens HTTP → snapshot) e, no fim, as verificações do QA.

O teste só roda com `EQUIVALENCE=true`, no job separado `equivalence` do CI (decisão do Tech Lead). Ele grava um relatório em markdown (tempo de drenagem por estratégia, chamadas HTTP, quantidade de achados) no resumo do job, e os logs do Compose quando uma estratégia falha ou não drena.

---

## 4. Garantia de equivalência EQ1–EQ8
*Donos: Tech Lead + QA (somente acréscimos)*

Para cada regra: como é garantida por construção (Tech Lead) e como é verificada (QA). Status atualizado por acréscimo, com marco e commit.

| Id | Regra | Garantia por construção | Verificação | Status |
|---|---|---|---|---|
| EQ1 | Mesma imagem e mesmo núcleo; `STRATEGY` só troca coordenação e consumidores | ADR 0006; leitura de `STRATEGY` só em `Fines.Api/Program.cs` e `Fines.Api/Composition/**`; regras de build únicas em `Directory.Build.props` | Teste A-03 (M1-QA-01); digest da imagem por campanha | M0: regras de build únicas (`f37ff1d`). A-03 pendente (M1) |
| EQ2 | Mesmo N: workers (E1) = handlers simultâneos por fila (E2/E3) | Parâmetro único `Pipeline:Concurrency` | Configuração e teste (M3/M4) | Pendente |
| EQ3 | Mesma serialização e mesmo esquema | `JsonSerializerOptions` único em `BuildingBlocks` (M1-SD-01); contratos num só lugar | Testes de contrato (M4) | Pendente |
| EQ4 | Idempotência em todas | Inbox (E2/E3); `UNIQUE(fine_id, step)` (E1) | M-01, M-03, M-06 | Pendente |
| EQ5 | Mesmo intervalo de Outbox em E2 e E3 | Parâmetro único `Outbox:PollingInterval` (10 ms inicial) | Configuração por execução | Pendente |
| EQ6 | Mesma configuração SQS | Módulo Terraform único para filas | `aws sqs get-queue-attributes` | Pendente |
| EQ7 | Mesmos recursos, bancos, auxiliares e dados | Módulo `ecs-service` único | Task definitions comparadas | Pendente |
| EQ8 | Mesma carga | `fines.jsonl` com semente fixa | Hash SHA-256 por execução | Pendente |

Acréscimo do Tech Lead (2026-11-26, ADR 0010): para que a verificação de equivalência multa a multa seja possível, toda regra de negócio foi definida como função da entrada, dos dados de referência e da ordem de chegada — nunca do instante de processamento nem da ordem de execução dos steps sob concorrência (ADR 0010, R4, R6 e R8).

Acréscimo do QA (2026-11-27, `test/m1-architecture`): **EQ1**, parte "nenhuma lógica dependente de `STRATEGY` fora da composição", verificada automaticamente por `A03_strategy_is_referenced_only_in_composition_root` (verde em `d0f0edf`; reprovação por violação deliberada registrada na seção 5.2). A parte "mesmo digest da imagem nas três execuções" continua pendente (M5).

Acréscimo do Tech Lead (2026-11-27, ADR 0012 e ADR 0013): **contagem de mensagens (D11) e unidade do TCC.** Publicações e entregas são contadas separadamente: E1 = 0; E2 = 2 × steps executados; E3 = 1 × steps executados (o `Event.FineReceived` dispara o Step 1; o Routing não publica). O TCC usa **mensagens na rede = publicações + entregas**: caminho completo E2 = 24 (12 + 12) e E3 = 12 (6 + 6); com 2 steps (`Duplicate`), E2 = 8 e E3 = 4, como no texto do TCC. Tabela completa por caminho, incluindo as chamadas HTTP, no ADR 0013 §3. O teste de contagem (M4) e `docs/results-schema.md` (M5) expõem publicações, entregas e a soma.

Acréscimo do Tech Lead (2026-11-27, fechamento do M1, `main` em `bc18775`): **desfecho × step → teste.** Todos os 14 desfechos dos 6 steps têm teste no domínio (aceitação, QA) e no handler (aplicação, Desenvolvedor Sênior); a transição de cada par (step, desfecho) é coberta por `StepTransitionTests.Next_follows_R10` e pela verificação exaustiva `StepTransitionTests.Table_covers_every_outcome_of_every_step` (`tests/Fines.Application.Tests/Pipeline/`).

| Step | Desfecho | Próximo step (R10) | Teste de domínio (`tests/Fines.Domain.Tests/Acceptance/PipelineOutcomeAcceptanceTests.cs`) | Teste de handler (`tests/Fines.Application.Tests/Steps/StepHandlerTests.cs`) |
|---|---|---|---|---|
| 1 `Capture` | `Registered` | 2 | `F01_valid_fine_in_fleet_with_active_rental_within_deadline_is_nominated` | `Capture_registers_new_fine_and_commits` |
| 1 `Capture` | `Duplicate` | 6 | `F04_duplicate_notice_skips_to_step_6_for_manual_review_without_other_effects` | `Capture_with_earlier_fine_with_same_notice_is_duplicate` |
| 2 `VehicleIdentification` | `Identified` | 3 | `F01_…` | `VehicleIdentification_with_fleet_vehicle_is_identified` |
| 2 `VehicleIdentification` | `NotInFleet` | 6 | `F05_plate_not_in_fleet_skips_to_step_6_for_manual_review` | `VehicleIdentification_without_fleet_vehicle_is_not_in_fleet` |
| 3 `DriverIdentification` | `Identified` | 4 | `F01_…` | `DriverIdentification_with_active_rental_and_driver_is_identified` |
| 3 `DriverIdentification` | `NoActiveRental` | 6 | `F06_no_active_rental_skips_to_step_6_for_manual_review`, `F06_rental_without_driver_in_user_service_is_no_active_rental_and_keeps_rental_id` | `DriverIdentification_without_active_rental_is_no_active_rental_and_skips_user_service`, `DriverIdentification_with_rental_but_unknown_driver_is_no_active_rental` |
| 4 `Classification` | `Classified` | 5 | `F01_…`; valores: `F09ClassificationAcceptanceTests` (24 pares) | `Classification_records_type_attributes` |
| 5 `DeadlineCheck` | `WithinDeadline` | 6 | `F01_…`; fronteiras: `R6DeadlineBoundaryAcceptanceTests` | `DeadlineCheck_returns_each_outcome` |
| 5 `DeadlineCheck` | `NearDeadline` | 6 | `F02_near_deadline_is_detected_in_step_5_and_still_nominated` | `DeadlineCheck_returns_each_outcome` |
| 5 `DeadlineCheck` | `Expired` | 6 | `F03_expired_deadline_is_detected_in_step_5_and_billed` | `DeadlineCheck_returns_each_outcome` |
| 6 `Routing` | `DriverNomination` | fim | `F01_…`, `F02_…`; tabela: `R8_routing_table` | `Routing_decides_from_recorded_state_and_marks_fine_completed` |
| 6 `Routing` | `Billing` | fim | `F03_…`; `R8_routing_table` | idem |
| 6 `Routing` | `ManualReview` | fim | `F04_…`, `F05_…`, `F06_…`; `R8_routing_table` | idem |

**Tabela de transição única (D11/EQ1), evidência do M1.** Busca em `src/` por mapeamento para um próximo step (`=> PipelineStep.<X>`): um único arquivo, `src/FineService/Fines.Application/Pipeline/StepTransition.cs`. Os nomes de desfecho vêm de `nameof(<Enum>.<Membro>)`, então renomear um desfecho quebra a compilação. Desfechos antecipados (`Duplicate`, `NotInFleet`, `NoActiveRental`) → `Routing`: linhas da tabela acima e `Next_follows_R10`. Ainda não há consumidores: os coordenadores chegam no M3 (E1) e no M4 (E2/E3); a prova de que os três usam esta tabela é critério de aceite desses marcos (ADR 0012, itens 3, 5 e 6).

Acréscimo do QA (2026-11-27, conferência da tabela desfecho × step → teste em `0fa7b8c`):
- Os 22 testes distintos citados na tabela e no parágrafo acima (23 menções; `Next_follows_R10` aparece duas vezes) existem em `tests/` de `main` (busca por nome com `git grep -w`).
- Os nomes de domínio coincidem com a rastreabilidade da seção 5.2. Cada linha cita um teste que de fato produz aquele desfecho.
- Ressalva: `Routing_decides_from_recorded_state_and_marks_fine_completed` testa a gravação de `completed_at` pelo handler, comportamento que o ADR 0013 substitui. A partir do M3 esse teste deve mudar de nome e de verificação, porque o handler só decide o encaminhamento e `completed_at = finished_at(6)` vira teste de integração do `StepExecutor`.
- As contagens de mensagens por caminho do ADR 0013 estão corretas. O texto do `QA.md` §5 conta uma publicação a mais em E3 (QA-009).

---

## 5. Testes e qualidade
*Dono: QA*

### 5.1 Como os testes são executados

- **Referência:** passos do `ci.yml` (`dotnet restore --locked-mode` → `dotnet format --verify-no-changes` → `dotnet build -c Release` → `dotnet test -c Release`). Até existir remoto no GitHub, rodam num clone limpo da branch na WSL Ubuntu (comando em `docs/tasks/M1.md`), porque o Smart App Control do Windows bloqueia DLLs recém-compiladas (seção 10, linhas do Tech Lead de 2026-11-26).
- **Execução da WSL:** além de `PATH`, é preciso exportar `DOTNET_ROOT=$HOME/.dotnet` para executar diretamente o executável de teste (`tests/<Projeto>/bin/Release/net10.0/<Projeto>`); sem ela o apphost falha com "You must install .NET to run this application". `dotnet test` não precisa dela.

### 5.2 Catálogo de casos implementados

#### Arquitetura (A-01..A-05) — `tests/Architecture.Tests`, M1-QA-01

As verificações combinam três fontes, para que uma violação não escape por um único caminho:
1. **grafo de projetos**: `.csproj`, incluindo pacotes injetados por `Directory.Build.props/.targets` e `GlobalPackageReference` de `Directory.Packages.props`;
2. **código-fonte** com comentários removidos e literais preservados: SQL dentro de strings e `$"{DateTime.UtcNow}"` são detectados; comentários como "nunca use `UtcNow`" não geram falso positivo;
3. **IL compilado**, via NetArchTest 1.3.2.

Alvo ausente (projeto ou pasta renomeada ou removida) conta como violação. Assim, nenhuma regra passa "no vazio".

| Id | Teste | Fonte | O que reprova |
|---|---|---|---|
| A-01 | `ArchitectureTests.A01_domain_project_references_no_project_and_no_package` | grafo | `ProjectReference`, `PackageReference` não analisador, `FrameworkReference` ou SDK diferente de `Microsoft.NET.Sdk` em `Fines.Domain` |
| A-01 | `ArchitectureTests.A01_domain_sources_use_no_infrastructure_namespace` | fonte | `Microsoft.EntityFrameworkCore`, `Npgsql`, `Amazon.`, `Microsoft.AspNetCore`, `Microsoft.Extensions`, `System.Net.Http`, `System.Data`, `Dapper`, `FluentValidation`, `BuildingBlocks`, `Fines.Application/Infrastructure/Api` |
| A-01 | `AssemblyDependencyTests.A01_domain_assembly_depends_on_no_solution_or_infrastructure_namespace` | IL | as mesmas dependências no assembly compilado |
| A-01 | `ProjectReferenceTests.Domain_does_not_reference_any_other_solution_assembly` (M0, Tech Lead) | IL | referência a assembly da solução. Mantido. Limitação observada: referência de projeto **não usada** no código é descartada pelo compilador e não aparece aqui; o teste de grafo acima cobre esse caso |
| A-02 | `ArchitectureTests.A02_application_closure_has_no_ef_core_npgsql_or_aws_sdk` | grafo | referência de projeto além de `Fines.Domain`/`BuildingBlocks`; EF Core, Npgsql, `AWSSDK.*`, Dapper ou ASP.NET Core em **qualquer** projeto do fecho transitivo |
| A-02 | `ArchitectureTests.A02_application_sources_use_no_ef_core_aws_sdk_or_concrete_http_client` | fonte | EF Core, Npgsql, `Amazon.`, `DbContext`, `DbSet<`, `HttpClient` concreto, camadas externas |
| A-02 | `AssemblyDependencyTests.A02_application_assembly_depends_on_no_ef_core_aws_sdk_or_outer_layer` | IL | as mesmas dependências no assembly compilado |
| A-03 | `ArchitectureTests.A03_strategy_is_referenced_only_in_composition_root` | fonte | fora de `Fines.Api/Program.cs` e `Fines.Api/Composition/**`: literal de string contendo `strategy` (ex.: `"STRATEGY"`, `"Pipeline:Strategy"`), literal `"E1"`/`"E2"`/`"E3"`, acesso `*Strategy.E{n}`. Os limites dos literais vêm de um analisador léxico, não de regex, para não confundir `"a" + strategy + "b"` com um literal |
| A-04 | `ArchitectureTests.A04_application_code_has_no_localstack_specifics` | fonte | em `src/**` (`.cs`, `.csproj`, `.json`, `.yml`, Dockerfile etc.): `localstack` (inclui `localhost.localstack.cloud`), `4566`, `ServiceURL = "..."` fixo, `ForcePathStyle`, `BasicAWSCredentials`, `AnonymousAWSCredentials` |
| A-05 | `ArchitectureTests.A05_fine_service_does_not_read_process_clock` | fonte | em `src/FineService`: `DateTime`/`DateTimeOffset` `.Now`/`.UtcNow`/`.Today`, `TimeProvider.System`, `GetUtcNow()`/`GetLocalNow()`. Lista de exceções vazia; cada entrada exigiria ADR |
| A-05 | `ArchitectureTests.A05_fine_service_sql_uses_only_clock_timestamp` | fonte | em `src/FineService` (`.cs` e `.sql`): `now()`, `CURRENT_TIMESTAMP`, `LOCALTIMESTAMP`, `CURRENT_TIME`, `transaction_timestamp()`, `statement_timestamp()` |
| A-05 | `ArchitectureTests.A05_column_default_sql_is_only_clock_timestamp` | fonte | `HasDefaultValueSql(...)` ou `defaultValueSql:` (migrations) com argumento diferente de exatamente `clock_timestamp()`; argumento não literal também reprova, porque não é verificável estaticamente |

**Controles da própria suíte** (`SelfTests/`, 74 casos), executados sobre árvores sintéticas temporárias:

| Grupo | Casos | Propriedade garantida |
|---|---|---|
| `Clean_tree_passes` | 9 | nenhuma regra acusa uma árvore mínima correta (controle negativo) |
| `Empty_tree_fails_instead_of_passing_vacuously` | 9 | toda regra reprova uma árvore sem os projetos esperados |
| `Planted_violation_is_detected` | 36 | cada padrão proibido, plantado numa árvore correta, é detectado (controle positivo) |
| `Allowed_construct_is_not_flagged` | 8 | construções legítimas passam: comentários, `clock_timestamp()` (em SQL e em `HasDefaultValueSql`), concatenação com variável `strategy`, pacotes analisadores |
| `Build_output_directories_are_ignored` | 1 | `bin/` e `obj/` não são varridos |
| `CSharpCommentStripperTests` | 11 | o removedor de comentários preserva literais (regulares, verbatim, interpolados, brutos `"""`, `'"'`) e números de linha |

**Evidência de reprovação por violação deliberada (exigência do M1-QA-01).**
- Data: 2026-11-27.
- Base: clone limpo de `test/m1-architecture` em `d0f0edf` na WSL.
- Script: `mutate.sh` (anexado à mensagem de revisão ao Tech Lead).
- Procedimento: para cada linha, uma única violação foi introduzida em `src/` e os 12 testes que verificam o repositório real (`ArchitectureTests`, `AssemblyDependencyTests`, `ProjectReferenceTests`) foram executados. Em seguida a violação foi revertida (`git checkout -- src && git clean -fd src`).
- Mutações de fonte e de projeto são avaliadas em tempo de teste, sem recompilar. As de IL foram recompiladas.

| Violação introduzida | Testes reprovados | Totais |
|---|---|---|
| nenhuma (linha de base) | — | 12 testes, 0 falhas |
| `Fines.Domain.csproj` ganha `ProjectReference` para `BuildingBlocks` | `A01_domain_project_references_no_project_and_no_package` | 12, 1 falha |
| `using Microsoft.EntityFrameworkCore;` em `Fines.Domain` | `A01_domain_sources_use_no_infrastructure_namespace` | 12, 1 falha |
| `Fines.Application.csproj` ganha `PackageReference` `AWSSDK.SQS` | `A02_application_closure_has_no_ef_core_npgsql_or_aws_sdk` | 12, 1 falha |
| `HttpClient` concreto em `Fines.Application` | `A02_application_sources_use_no_ef_core_aws_sdk_or_concrete_http_client` | 12, 1 falha |
| `const string Key = "STRATEGY"` em `Fines.Infrastructure` | `A03_strategy_is_referenced_only_in_composition_root` | 12, 1 falha |
| `"http://localhost.localstack.cloud:4566"` em `Fines.Infrastructure` | `A04_application_code_has_no_localstack_specifics` | 12, 1 falha |
| `DateTimeOffset.UtcNow` em `Fines.Infrastructure` | `A05_fine_service_does_not_read_process_clock` | 12, 1 falha |
| SQL `UPDATE fine SET completed_at = now()` | `A05_fine_service_sql_uses_only_clock_timestamp` | 12, 1 falha |
| SQL `... finished_at = statement_timestamp()` | `A05_fine_service_sql_uses_only_clock_timestamp` | 12, 1 falha |
| `HasDefaultValueSql("CURRENT_TIMESTAMP")` | `A05_column_default_sql_is_only_clock_timestamp`, `A05_fine_service_sql_uses_only_clock_timestamp` | 12, 2 falhas |
| tipos de `Fines.Domain` e `Fines.Application` usando `System.Net.Http.HttpClient` (recompilado) | `A01_domain_sources_...`, `A02_application_sources_...`, `AssemblyDependencyTests.A01_...`, `AssemblyDependencyTests.A02_...` | 12, 4 falhas |
| nenhuma, após reverter e recompilar | — | 12, 0 falhas |

Cada teste de A-01 a A-05 escrito pelo QA reprovou em pelo menos uma violação deliberada, e nenhuma violação reprovou um teste de outra regra. O teste do M0 (`ProjectReferenceTests`) não foi reexercitado aqui; sua verificação negativa está registrada pelo Tech Lead na seção 1.

#### Arquitetura no M2 (M2-QA-01, parte genérica) — `tests/Architecture.Tests`

Estas regras valem para todo o `src/**`. Por isso os serviços auxiliares do M2 ficam cobertos assim que existirem, sem mudança no teste. As verificações por serviço (equivalentes de A-01/A-02 e "um banco por serviço") vêm num segundo PR, depois do M2-SD-01.

| Id | Teste | O que reprova |
|---|---|---|
| A-05 (escopo ampliado) | `A05_fine_service_does_not_read_process_clock`, `A05_fine_service_sql_uses_only_clock_timestamp`, `A05_column_default_sql_is_only_clock_timestamp` | as mesmas regras do M1, agora em todo o `src/**` e não só em `src/FineService` |
| D8 | `D8_no_test_double_types_in_production_code` | declaração de `class`, `record`, `struct` ou `interface` com nome `Fake*`, `Stub*`, `Mock*` ou `InMemory*`, ou `namespace` terminado em `.Testing`, em `src/**`. É mais restrito que "não registrado na DI": um dublê declarado em produção fica a uma linha da composição |
| D8 | `D8_no_test_double_in_composition_or_configuration` | referência a esses nomes, `UseInMemoryDatabase` ou `.Testing.` em código de produção ou em `appsettings*.json` |
| D8 | `D8_no_test_or_mocking_package_in_production_projects` | pacote de teste, mock ou banco em memória (`xunit*`, `Moq`, `NSubstitute*`, `FakeItEasy*`, `Testcontainers*`, `Microsoft.EntityFrameworkCore.InMemory`, `Microsoft.AspNetCore.Mvc.Testing` etc.) no fecho de qualquer projeto de `src/**`, inclusive via `Directory.Build.*` |

Self-tests novos: 9 violações plantadas (uma delas de A-05 em `src/RentalService`) e 2 construções permitidas (nome de dublê em comentário; `Stubborn`/`MemoryBudget`, que não são dublês).

**Reprovação por violação deliberada.**
- Data: 2026-11-27. Base: clone limpo de `52552b2` na WSL, com os 12 testes de `ArchitectureTests`.
- Procedimento: uma violação por vez, revertida em seguida.

| Violação introduzida | Testes reprovados | Totais |
|---|---|---|
| nenhuma (linha de base) | — | 12, 0 falhas |
| `internal sealed class FakeVehicleClient` em `Fines.Infrastructure` | `D8_no_test_double_types_in_production_code`, `D8_no_test_double_in_composition_or_configuration` | 12, 2 falhas |
| `UseInMemoryDatabase(...)` em `Fines.Api` | `D8_no_test_double_in_composition_or_configuration` | 12, 1 falha |
| `appsettings.json` com `"StubVehicleClient"` | `D8_no_test_double_in_composition_or_configuration` | 12, 1 falha |
| `Fines.Infrastructure.csproj` com `PackageReference` `Moq` | `D8_no_test_or_mocking_package_in_production_projects` | 12, 1 falha |
| `DateTime.UtcNow` em `src/BuildingBlocks` (fora de `src/FineService`) | `A05_fine_service_does_not_read_process_clock` | 12, 1 falha |
| nenhuma, após reverter | — | 12, 0 falhas |

A violação de A-05 em `src/BuildingBlocks` passaria pelo escopo do M1. Ela reprovou agora, o que mostra que a ampliação do escopo tem efeito.

#### Gerador de dados (M2-QA-04) — `tests/Datagen.AcceptanceTests`, etapa "Datagen determinism" do CI

Execução em processo (`Generator.Generate`) com `--fines 10000` e os demais parâmetros nos valores padrão do M2.md: 10 000 veículos, 40 000 condutores, 200 000 locações, 50 tipos. São 32 testes.
- **EQ8:** mesma semente → bytes idênticos em cada um dos cinco arquivos de dados; semente diferente → **todos** os cinco mudam; os hashes do manifesto são os dos arquivos gravados; UTF-8 sem BOM e só LF.
- **Composição, por um oráculo independente:** cada multa é reclassificada a partir dos arquivos brutos, aplicando chave R4, frota, locação ativa R7, condutor e prazo R6. A contagem por classe tem de bater com o manifesto. As cotas padrão dão contagens exatas, e a regra do maior resto fica a menos de 1 da cota.
- **Garantias de geração:**
  - duplicata a ≥ 1 000 linhas da original, com ≥ metade grafada de outro jeito;
  - ≥ 1 h de toda fronteira do R6;
  - multas sem locação a ≥ 1 h de toda fronteira de locação;
  - no máximo uma locação ativa por instante.
- **Dados de referência:**
  - ids, placas e códigos únicos, com placas gravadas normalizadas;
  - tipos de infração válidos e chaves estrangeiras existentes;
  - nenhuma sobreposição de locações (ADR 0014);
  - toda multa é payload válido de `FineIntakeValidator`, com código existente.

**Sensibilidade a erros do gerador** (2026-11-27, clone limpo na WSL). Um erro por vez, revertido em seguida; linha de base com 0 falhas antes e depois:

| Erro introduzido | Testes que reprovaram |
|---|---|
| estado do PRNG misturado com `Environment.TickCount64` (não determinismo) | `EQ8_same_seed_and_parameters_give_identical_bytes` (5 casos) |
| `infraction_types` ignora a semente | `EQ8_different_seed_changes_every_data_file` |
| intervalo mínimo de duplicata 900 em vez de 1 000 | `Every_generation_guarantee_holds_for_every_fine` |
| multa sem locação sem a margem de 1 h | `Every_generation_guarantee_holds_for_every_fine` |
| `NearDeadline` sem a margem de 1 h | `Every_generation_guarantee_holds_for_every_fine` |
| duplicatas nunca regrafadas | `At_least_half_of_the_duplicates_are_spelled_differently_from_their_original` |
| locações consecutivas sobrepostas | os 32 testes (a geração aborta) |

**Hashes SHA-256** (WSL, `de654ba`, `datagen generate --fines 10000`, demais parâmetros padrão). A identidade da carga são estes cinco hashes, não o do manifesto. A execução no GitHub publica os mesmos hashes no resumo do job.

| Arquivo | semente 20261127 (duas execuções) | semente 20261128 |
|---|---|---|
| `vehicles.csv` | `d449ca79e08e12368863352fd286b6a69efc0da63ba5b0ba53953c365a17f3c7` | `4aa15561f266fde8803d84dc66b0a2905c3ac82c5e970f85e2ecc3bb11964feb` |
| `drivers.csv` | `59fe566be065c38d9f0e620b99feb42ec1a98fa9084c2e66389211097337f1e5` | `7e6ef1218f457fa9b92f3e70c36e012d70bb62572ed21760060c37252d9962b7` |
| `rentals.csv` | `f9e991f4740e77dcf025c72dc8f1ca1681a356063ddd0a69d01fb67526894731` | `43ea9a8ec6051d150cbbe9dbdec2fe4d9dd3480290b7701945ec2c497734de37` |
| `infraction_types.csv` | `fda95df50f50fb3519ebe0c330c516b6a08bb6062cc2441509b3404ee27d8742` | `9f62b963fc5d3ccfc9cc67a5b6b268edf5cd6f247de74ef89fb18fc5063200cf` |
| `fines.jsonl` | `88392fed91429ad9770f4963f1afc82b06b459763d3343ee9bb66950c221d05e` | `49691b5cef58efb6463106b068ec903a97c36b4f381f6e5a3e030549d5360f9d` |
**Confirmação no GitHub Actions** (execução `46097008736`, `ubuntu-24.04`, PR #33 mesclado via #35): a etapa "Datagen determinism" produziu exatamente os mesmos dez hashes da tabela acima. Os cinco arquivos da semente 20261127 saíram idênticos nas duas execuções, e os cinco da semente 20261128 diferentes. Como coincidem também com a WSL local, o gerador é determinístico entre ambientes Linux distintos, e não só entre duas execuções na mesma máquina.

Pendente: a verificação sobre o banco Rental **carregado** (nenhuma locação ativa para multas sem locação, nenhuma sobreposição, via Testcontainers) entra junto com o M2-QA-02, quando o esquema real do Rental Service existir.

#### Funcionais de domínio (F-01..F-09) — `tests/Fines.Domain.Tests/Acceptance`, M1-QA-02
Testes escritos contra a API pública de `docs/tasks/M1.md`, independentes dos testes unitários do Sênior. O oráculo vem do ADR 0010, nunca do código testado: os 24 valores de F-09 foram calculados à mão a partir da tabela R5. Cada cenário verifica também o conjunto de steps executados, que é a grandeza comparada pelo teste de equivalência.

| Caso | Teste(s) (`Fines.Domain.Tests.Acceptance`) | Steps esperados |
|---|---|---|
| F-01 | `PipelineOutcomeAcceptanceTests.F01_valid_fine_in_fleet_with_active_rental_within_deadline_is_nominated` | 1–6 |
| F-02 | `...F02_near_deadline_is_detected_in_step_5_and_still_nominated` | 1–6 |
| F-03 | `...F03_expired_deadline_is_detected_in_step_5_and_billed` | 1–6 |
| F-04 | `...F04_duplicate_notice_skips_to_step_6_for_manual_review_without_other_effects`; chave R4 em `F07InfractionNoticeAcceptanceTests.F04_key_differently_spelled_copies_of_a_notice_are_equal` | 1, 6 |
| F-05 | `...F05_plate_not_in_fleet_skips_to_step_6_for_manual_review` | 1, 2, 6 |
| F-06 | `...F06_no_active_rental_skips_to_step_6_for_manual_review`, `...F06_rental_without_driver_in_user_service_is_no_active_rental_and_keeps_rental_id` | 1, 2, 3, 6 |
| F-07 | `F07LicensePlateAcceptanceTests.*` (R3), `F07InfractionNoticeAcceptanceTests.F07_*` (R1), `F07FineReceiveAcceptanceTests.*` (invariantes). Validador de payload: pendente (M1-SD-06 / M1-QA-04) | — |
| F-08 | M2 (lista abaixo) | — |
| F-09 | `F09ClassificationAcceptanceTests.*`: 24 combinações; multiplicador, severidade e código inválidos; regressão QA-004 | — |
| R6 | `R6DeadlineBoundaryAcceptanceTests.*`: restante de 30 d, 5 d + 1 tick, 5 d, 1 tick, 0, −1 tick, −10 d (política e entidade); independência de fuso | — |
| R8 | `PipelineOutcomeAcceptanceTests.R8_routing_table` (6 linhas) | conforme a linha |
| R11 | `...R11_no_step_runs_after_routing_and_routing_is_not_reentrant`, `...R11_routing_requires_an_early_outcome_or_a_completed_deadline_check` | — |

Total: 109 testes de aceitação em `187350c`.

**Sensibilidade a erros de regra** (2026-11-27, clone limpo de `187350c` na WSL). Um erro plausível por vez foi introduzido no domínio e depois revertido:

| Erro introduzido | Falhas (de 109) | Testes reprovados |
|---|---|---|
| nenhum | 0 | — |
| R6: `NearDeadline` com `<` em vez de `<=` | 4 | `R6_boundary_through_policy_and_through_fine`, `R6_outcome_depends_on_instants_not_on_utc_offsets` |
| R6: `Expired` com `< 0` em vez de `<= 0` | 2 | `R6_boundary_through_policy_and_through_fine`, `R8_routing_table` |
| R8: `Expired` → `ManualReview` | 2 | `F03_expired_deadline_is_detected_in_step_5_and_billed`, `R8_routing_table` |
| R5: valor-base de `Serious` = 195,32 | 7 | `F09_points_and_amount_match_the_R5_table`, `F01_...` |
| R7: locação sem condutor tratada como `Identified` | 1 | `F06_rental_without_driver_in_user_service_is_no_active_rental_and_keeps_rental_id` |
| nenhum, após reverter | 0 | — |

**F-08 — casos definidos agora, implementação no M2 (Rental Service, ADR 0010 R7).** Regra: locação ativa em `t` sse `start_at ≤ t < end_at`, com `end_at IS NULL` significando "em curso".

| Caso | Dados | Esperado |
|---|---|---|
| F-08a | `t = start_at` | ativa (início inclusivo) |
| F-08b | `t = start_at − 1 tick` | nenhuma locação ativa |
| F-08c | `t = end_at` | não ativa (fim exclusivo) |
| F-08d | `t = end_at − 1 tick` | ativa |
| F-08e | `end_at = NULL`, `t` muito após `start_at` | ativa |
| F-08f | locações consecutivas do mesmo veículo, R1 `[a, b)` e R2 `[b, c)`; `t = b` | somente R2, nunca as duas |
| F-08g | `t` igual ao mesmo instante expresso em fusos diferentes (`−03:00` × `Z`) | comparação por instante, não por hora local |
| F-08h | locação ativa cujo `driver_id` não existe no User Service | Step 3 → `NoActiveRental` (R7) |

### 5.3 Resultados por execução

| Data | Branch / commit | Onde | Comando | Total | Aprovados | Falhas | Observação |
|---|---|---|---|---|---|---|---|
| 2026-11-27 | `test/m1-architecture` / `d0f0edf` | WSL, clone limpo | passos do `ci.yml` | 86 | 86 | 0 | todos em `Architecture.Tests`. `Fines.Domain.Tests` e `Fines.Application.Tests` ainda não têm testes |
| 2026-11-27 | `test/m1-acceptance` / `4a3599b` (pré-rebase; hoje `6b748ae`) | WSL, clone limpo | passos do `ci.yml` | 259 | 258 | 0 | 1 ignorado de propósito: regressão de QA-004, ainda aberto naquela base |
| 2026-11-27 | `test/m1-acceptance` / `4fd290c` (pré-rebase; hoje `d307379`) | WSL, clone limpo | passos do `ci.yml` | 265 | 263 | 1 | falha no **próprio teste**: o escape `\u` se perdeu na edição e gerou o caso ASCII válido `"DETR0131"`; os casos de placa equivalentes passavam por motivo errado. Corrigido em `d71772c` |
| 2026-11-27 | `test/m1-acceptance` / `187350c` | WSL, clone limpo | passos do `ci.yml` | 352 | 352 | 0 | 109 de aceitação; regressão de QA-004 reativada e verde |
| 2026-11-27 | `test/m2-architecture` / `52552b2` (sobre `bafef94`) | WSL, clone limpo | passos do `ci.yml` | 515 | 515 | 0 | parte genérica do M2-QA-01 (D8; A-05 em `src/**`); cobertura inalterada: 98,9% de linhas, 100% de ramos |

### 5.4 Cobertura (M1-QA-03)
**Ferramentas** (aceitas pelo Tech Lead em 2026-11-27):

| Ferramenta | Versão | Licença | Papel |
|---|---|---|---|
| `coverlet.MTP` | 10.1.1 | MIT | extensão do Microsoft.Testing.Platform; referenciada por todos os projetos de teste via `tests/Directory.Build.props`. Não altera a versão resolvida do MTP (2.5.2) |
| `dotnet-reportgenerator-globaltool` | 5.6.1 | Apache-2.0 | ferramenta local (`.config/dotnet-tools.json`); une os relatórios por projeto em Cobertura, resumo markdown e HTML |
| `Microsoft.Testing.Extensions.CodeCoverage` | 18.12.0 | arquivo de licença próprio da Microsoft (não OSI) | **rejeitada**, pela regra de licenças do ADR 0011 |

**Comando único** (reproduz os números por assembly a partir da raiz do repositório, após o build):

```bash
dotnet test -c Release --no-build --results-directory TestResults --coverlet --coverlet-output-format cobertura --coverlet-include "[Fines.*]*" --coverlet-include "[BuildingBlocks]*" --coverlet-exclude "[*.Tests]*" && dotnet tool restore && dotnet reportgenerator -reports:"TestResults/**/coverage*.cobertura*.xml" -targetdir:coverage-report -reporttypes:"Cobertura;MarkdownSummaryGithub;Html"
```

No CI (`ci.yml`, passos depois do build), o resumo vai para o resumo do job e `coverage-report/` é publicado como artefato. Ainda **não há limite mínimo**: os limites do M1 (100% de ramos nos tipos de regra, ≥ 90% de linhas) passam a valer no fim do M1.

**Medições:**

| Data | Branch / commit | Onde | Testes | Linhas | Ramos | Por assembly (linhas / ramos) |
|---|---|---|---|---|---|---|
| 2026-11-27 | `test/m1-coverage` / `7a8f2d0` (sobre `main` `a01126d`) | WSL, clone limpo, passos do `ci.yml` incluindo "Verify lock files are current" | 380/380 | 97,9% (187 de 191) | 100% (116 de 116) | `Fines.Domain` 100% / 100%, com 100% em `DeadlinePolicy`, `Fine`, `InfractionNotice`, `InfractionType`, `LicensePlate` e `SeverityPolicy`. `Fines.Application` 100% / 100% (`StepResult`, `StepTransition`). `Fines.Api` 0%: as 4 linhas de `Program.cs` não têm teste, o que é esperado no M1. `BuildingBlocks` e `Fines.Infrastructure` sem linhas cobríveis nessa base |
| 2026-11-27 | `test/m1-coverage` / `f4afd45` (PR #6) | GitHub Actions, `ubuntu-24.04`, execução `45995379463` | 380/380 | 97,9% (187 de 191) | 100% (116 de 116) | idêntico à linha anterior. Todos os passos do `ci.yml` com sucesso; artefato `coverage-report` publicado |

O ReportGenerator marca "Method coverage" como recurso pago; usamos só linhas e ramos.

### 5.5 Defeitos e achados

| Id | Título | Estratégias afetadas | Impacto no experimento | Situação |
|---|---|---|---|---|
| QA-001 | `[toolchain][all] .NET 10 SDK missing on dev machine (only 8.0.427)` | todas, igualmente | bloqueava o build | Resolvido pelo Tech Lead: SDK 10.0.404 + `global.json` (`rollForward: disable`) |
| QA-002 | `[deps][all] FluentAssertions >= 8 is commercially licensed` | nenhuma (dependência de teste) | risco de licença na publicação do código | Prevenido antes da adoção: vetado no `Directory.Packages.props` (ADR 0011); asserções com xUnit `Assert` |
| QA-003 | `[test][all] M0 A-01 test misses unused ProjectReference` | nenhuma | o teste por `GetReferencedAssemblies` não vê referência de projeto sem uso no código | Coberto pelo teste de grafo `A01_domain_project_references_no_project_and_no_package`; o teste do M0 foi mantido |
| QA-004 | `[domain][all] InfractionType.Create accepts code with trailing newline ("7455-0\n")` | todas, igualmente | o Step 4 lançaria exceção (defeito) para um tipo com `\n` final; não é assimétrico entre estratégias. Causa: regex com `$`, que em .NET casa antes de um `\n` final | Confirmado em `4a3599b` ("No exception was thrown"). Corrigido pelo Sênior com `\z` (`472efd2`); regressão verde em `187350c` |
| QA-005 | `[review][all] InfractionType unit test derives expected points from SeverityPolicy` | nenhuma | um erro na tabela R5 passaria no teste unitário de `InfractionType` | Mitigado pelo oráculo independente de F-09 (o erro introduzido 195,32 reprovou 7 testes) |
| QA-006 | `[test][all] probe: non-ASCII letters folded to [A-Z] by uppercasing?` | nenhuma | hipótese: `ı`/`ſ` virariam `I`/`S` e seriam aceitos | Refutada por sonda na WSL (rejeitados com `InvariantGlobalization=true`); fixado em testes |
| QA-007 | `[build][all] stale packages.lock.json records Fines.Domain -> BuildingBlocks` | nenhuma | os lock files de `f37ff1d` (M0) registravam `Fines.Domain → BuildingBlocks` e a aresta transitiva nos projetos dependentes, sem referência correspondente em nenhum `.csproj`. Origem: verificação negativa do A-01 no M0. `restore --locked-mode` não detecta, porque só confere pacotes. Sem efeito em tempo de execução, mas o repositório publicado descreveria uma dependência que viola a regra 3 | Encontrado de forma independente pelo Desenvolvedor Sênior e pelo QA (regeneração dos lock files em `test/m1-coverage`). **Corrigido pelo PR #2** (`f49c5f4`, Tech Lead): lock files regenerados e passo de CI "Verify lock files are current" (`restore --force-evaluate` + `git diff --exit-code`), que cobre todos os projetos. O teste de arquitetura proposto pelo QA foi recusado por ser redundante com esse passo |
| QA-008 | `[review][all] PR #11: completed_at < finished_at(6) by construction; R4 key depends on Step 1 timing` | todas, igualmente (1); risco de assimetria sob carga (2) | (1) com o R9 original, o handler do Step 6 gravava `completed_at` antes de o `StepExecutor` gravar `finished_at(6)`: a V-03 reprovaria 100% das execuções e a decomposição da V-04 teria parcela negativa no Step 6. (2) se `/intake` gravasse o auto sem normalizar, uma duplicata capturada antes da original passaria despercebida, conforme a ordem de execução, que difere entre E1, E2 e E3 | Encontrados na revisão do QA do PR #11 (M1-QA-04, `2b8228f`; o código seguia o R9 tal como escrito). Resolvidos pelo ADR 0013 (PR #12 e esclarecimento no #13): (1) `completed_at = finished_at(6)`, o mesmo `clock_timestamp()`, gravados pelo `StepExecutor` numa única instrução, substituindo o R9 (opção (b) do QA); (2) `/intake` grava o par normalizado por `InfractionNotice.TryCreate`. Ambos têm teste de integração exigido no M3. Registrado também como T-06 |
| QA-009 | `[spec][E3] QA.md section 5 overcounts E3 publications by one` | E3 (só a especificação) | o critério "E3 = 1 publicação por step executado (mais o evento inicial)" dá 7 no caminho completo e 3 em `Duplicate`. O ADR 0013 e o `QA.md` §1 dão 6 e 2: o evento inicial dispara o Step 1 e o Step 6 não publica, então publicações = steps executados. O teste de mensagens do M4 usará a tabela do ADR 0013 | **Corrigido** (branch `docs/qa-md-message-counts`): `QA.md` §5 agora diz "E2 = 2 publicações e 2 entregas por step executado; E3 = 1 publicação e 1 entrega por step executado; o evento inicial (`Event.FineReceived`) conta como o do Step 1; o Step 6 (`Routing`) não publica", com o texto aprovado pelo autor (via Supervisor e Tech Lead) e conferido contra todas as linhas da tabela do ADR 0013 §3 |
| QA-010 | `[ci][all] coverage gate checks Fines.Application lines per assembly, not Steps/` | nenhuma hoje | o M1.md exige ≥ 90% de linhas em `Fines.Application/Steps`; `tools/ci/coverage_gate.py` mede o assembly inteiro. Classes bem cobertas fora de `Steps/` poderiam mascarar uma queda em `Steps/`. Ramos: o gate exige 100% em todo `Fines.Domain` e `Fines.Application`, o que é mais forte que o M1.md (tipos de regra e `StepTransition`) | Observação (nit). Hoje `Fines.Application` está em 100%. Sugestão ao Tech Lead: aplicar o limite por classe às classes `Fines.Application.Steps.*` do Cobertura unido |

---

## 6. Ambientes
*Dono: Desenvolvedor Sênior*

### 6.1 Desenvolvimento local

Máquina: Windows 11 Home Single Language 10.0.26300. SDK .NET 10.0.404 instalado no perfil do usuário (`C:\Users\dudxs\AppData\Local\Microsoft\dotnet`), fixado por `global.json` (`rollForward: disable`). Para usá-lo no Windows: `PATH` com esse diretório primeiro e `DOTNET_ROOT` apontando para ele.

**Os testes não rodam no Windows desta máquina** (seção 6.6, problema 1). Fluxo adotado pelo Desenvolvedor Sênior:

- O build no Windows funciona: `dotnet build -c Release`.
- Os testes rodam na WSL2: Ubuntu 26.04.1 LTS, kernel 6.18.58.1-microsoft-standard-WSL2, SDK 10.0.404 em `~/.dotnet`.
- O worktree (`../mm-senior`) é copiado para `~/mm-senior` com `rsync -a --delete --exclude bin --exclude obj --exclude .git`, usando rsync 3.4.1. O TDD exige rodar testes de código ainda sem commit, por isso a cópia em vez de `git clone`.
- Em seguida rodam, nesta ordem: `dotnet restore --locked-mode`, `dotnet build -c Release --no-restore`, `dotnet format --verify-no-changes --no-restore` e `dotnet test -c Release --no-build`.
- Ambiente: `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`.
- O script interrompe no primeiro estágio que falhar. Isso evita que uma falha de build passe despercebida e os testes rodem sobre binários antigos (seção 6.6, problema 3).

Os testes de arquitetura (A-01 a A-05) localizam a raiz do repositório pela pasta `.git`, que a cópia não inclui; por isso o script define `ARCH_TESTS_REPO_ROOT=~/mm-senior`.

Antes de pedir revisão vale o comando do `docs/tasks/M1.md` ("Working agreement"): clone limpo do branch na WSL.

**A partir do M2** (2026-11-27), o Desenvolvedor Sênior trabalha num clone comum em `C:\Users\dudxs\dev\mm-senior`: fora da pasta do OneDrive e sem worktree. O motivo são os problemas 6 e 7 da seção 6.6, e o Tech Lead aprovou. O `rsync` passou a copiar desse clone, e restore e build rodam com `-m:2` (problema 5).

**Testes de integração com PostgreSQL** (Testcontainers) precisam de um daemon Docker. O Docker Desktop do Windows está ligado, mas a integração com a distribuição Ubuntu da WSL não está ativada (problema 8), e o Smart App Control impede rodar os testes no Windows. Por isso eles rodam dentro de um contêiner do SDK, usando o Docker do Windows pelo socket montado:

```
docker run --rm -v //var/run/docker.sock:/var/run/docker.sock -v "C:/Users/dudxs/dev/mm-senior:/src:ro" \
  -e CI=true -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
  mcr.microsoft.com/dotnet/sdk:10.0.404 bash <script: copia /src para /work, restore --locked-mode, build, test>
```

`CI=true` faz o teste falhar, em vez de ser pulado, se o Docker não estiver acessível. `TESTCONTAINERS_HOST_OVERRIDE` aponta para o host as portas dos contêineres que o Testcontainers cria. A cópia para `/work` evita gravar `bin`/`obj` no checkout do Windows.

**Ambiente completo de desenvolvimento (v0, fatia 4).** `docker-compose.dev.yml` sobe 4 bancos `postgres:17.11` (um por serviço), o LocalStack (imagem derivada de `localstack/localstack:2026.10.7` com o script de filas embutido em `infra/localstack/Dockerfile`), os três serviços auxiliares e o Fine Service. O `Dockerfile` da raiz é único e parametrizado por `PROJECT`/`ASSEMBLY`: o Fine Service é uma única imagem para E1, E2 e E3, e a estratégia vem só de `STRATEGY` na hora de subir. O token do LocalStack vem só do ambiente (`LOCALSTACK_AUTH_TOKEN`); o Compose recusa subir sem ele.

```
STRATEGY=E1 docker compose -f docker-compose.dev.yml up -d --build --wait
```

Portas publicadas: Fine Service 18080, Vehicle 18081, Rental 18082, User 18083, bancos 15432–15435, LocalStack 4566 (todas configuráveis por variáveis `*_PORT`). As credenciais dos bancos (`fines`/`fines`) valem só para esses contêineres locais.

### 6.2 Cenário A — LocalStack
*(pendente — M5)*

### 6.3 Cenário B — AWS
*(pendente — M6)*

### 6.4 Versões fixadas

Versões lidas de `global.json`, `Directory.Build.props`, `Directory.Packages.props` e `packages.lock.json` (campo `resolved`), em `6f9ef1d`.

| Item | Versão | Onde está fixada |
|---|---|---|
| SDK .NET | 10.0.404 | `global.json` (`rollForward: disable`) |
| Target framework | `net10.0` | `Directory.Build.props` |
| Versão da linguagem C# | 14.0 | `Directory.Build.props` (`LangVersion`) |
| Nível de análise | `10.0-recommended` | `Directory.Build.props` (`AnalysisLevel`) |
| `xunit.v3` | 4.0.3 | `Directory.Packages.props` |
| `Microsoft.Testing.Platform` / `.MSBuild` | 2.5.2 (transitivo de `xunit.v3`) | `packages.lock.json` |
| `NetArchTest.Rules` | 1.3.2 | `Directory.Packages.props` |

Acréscimos do M2 (branch `feat/m2-datagen`; versões aprovadas pelo Tech Lead em 2026-11-27):

| Item | Versão | Licença | Onde está fixada |
|---|---|---|---|
| `Npgsql` | 10.0.4 | PostgreSQL License (OSI) | `Directory.Packages.props`. Linha 10, a mesma do `Npgsql.EntityFrameworkCore.PostgreSQL` 10 / EF Core 10 (.NET 10 LTS); a 11.0.0 existia e não foi usada |
| `Testcontainers.PostgreSql` | 4.17.0 | MIT | `Directory.Packages.props` |
| Imagem PostgreSQL | `postgres:17.11` (publicada em 2026-11-06 no Docker Hub) | PostgreSQL License | `tests/Shared/TestImages.cs` (constante única para todos os projetos de teste) e, na SD-05, `docker-compose.dev.yml`. A versão do RDS no cenário B será 17.x, definida no M6 |
| Imagem do SDK para testes de integração locais | `mcr.microsoft.com/dotnet/sdk:10.0.404`, digest `sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d` | MIT | só no fluxo local da seção 6.1; o CI usa `actions/setup-dotnet` com `global.json` |
| Docker Desktop (servidor) | 29.9.2 | — | máquina de desenvolvimento (`docker version`) |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 (publicado em 2026-11-20) | PostgreSQL License (OSI) | `Directory.Packages.props` (fatia 1). Exige EF Core 10.0.15 |
| `Microsoft.EntityFrameworkCore`, `.Relational`, `.Design` | 10.0.15 | MIT | `Directory.Packages.props`; mesma versão do runtime do SDK 10.0.404 |
| `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore` | 10.0.15 | MIT | `Directory.Packages.props` (`/health` dos serviços auxiliares) |
| `Microsoft.Extensions.Http`, `Microsoft.Extensions.Configuration.Abstractions` | 10.0.15 | MIT | `Directory.Packages.props` (clientes do Fine Service) |
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.15 | MIT | `Directory.Packages.props` (só testes) |
| `dotnet-ef` | 10.0.15 | MIT | `.config/dotnet-tools.json` (ferramenta local; gera as migrations) |
| `Microsoft.Extensions.Hosting.Abstractions` | 10.0.15 | MIT | `Directory.Packages.props` (fatia 2: `BackgroundService` dos workers da E1) |
| `AWSSDK.EventBridge`, `AWSSDK.SQS` | 4.1.0.2 (publicados em 2026-11-17) | Apache-2.0 | `Directory.Packages.props` (fatia 3a). A 4.1.0.3 saiu em 2026-12-01, recente demais |
| `AWSSDK.Core` | 4.1.1.2 (publicado em 2026-11-19) | Apache-2.0 | `Directory.Packages.props` (fixado; dependência transitiva) |
| `Testcontainers.LocalStack` | 4.17.0 | MIT | `Directory.Packages.props` (só testes) |
| Imagem LocalStack | `localstack/localstack:2026.10.7` | licença LocalStack (plano Student) | `tests/Shared/TestImages.cs`; exige `LOCALSTACK_AUTH_TOKEN`, lido só do ambiente (variável de usuário no Windows; secret no GitHub) |

Providers do Terraform: a registrar no M5. A imagem do LocalStack está na tabela acima (fatia 3a).

### 6.5 Diferenças de configuração entre A e B
*(pendente)*

### 6.6 Problemas encontrados

| # | Data | Problema | Causa | Solução adotada |
|---|---|---|---|---|
| 1 | 2026-11-26 | `dotnet test` no Windows falha com `FileLoadException` (0x800711C7, "Uma política de Controle de Aplicativo bloqueou este arquivo") ao carregar DLLs recém-compiladas (ex.: `Fines.Domain.dll`) | Smart App Control do Windows ligado (`HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy`, `VerifiedAndReputablePolicyState = 1`), que bloqueia binários sem assinatura e sem reputação. Problema do ambiente, não do código (seção 10, registro do Tech Lead) | Nenhuma configuração de segurança do Windows foi alterada. O build continua no Windows; os testes rodam na WSL2 Ubuntu com o SDK 10.0.404 em `~/.dotnet` (seção 6.1) |
| 2 | 2026-11-26 | O SDK na WSL aborta ao iniciar: "Couldn't find a valid ICU package installed on the system" | A distribuição WSL não tem `libicu` | `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` nos comandos executados na WSL. Efeito colateral: avisos `NETSDK1188` (locale `zh-hant` não reconhecido em recursos de `Microsoft.Testing.Platform.MSBuild`), ignorados por não afetarem o build. Os projetos já usam `InvariantGlobalization=true` em tempo de execução, então o comportamento testado é o mesmo |
| 3 | 2026-11-27 | A primeira versão do script de testes da WSL filtrava a saída do build sem verificar o código de saída. Com um erro de compilação, os testes rodaram sobre os binários antigos e mostraram um resultado que não correspondia ao código atual | Erro no script (código de saída do build ignorado) | Script reescrito com `set -eo pipefail` e parada explícita em cada estágio (restore, build, format, test). Nenhum resultado registrado neste relatório veio da versão defeituosa |
| 4 | 2026-11-27 | Restore na WSL interrompido com `Restore canceled!` e `MSB4166: Child node ... exited prematurely` | A VM da WSL reiniciou durante o comando (`uptime` = 3 min logo depois), provavelmente por ação de outra sessão compartilhando a mesma distribuição | Reexecução do comando, com êxito. Se o problema se repetir, combinar entre os papéis que ninguém roda `wsl --shutdown` durante a execução de outro |
| 5 | 2026-11-27 | Recorrência do problema 4: `MSB4166` no build do clone limpo; `uptime` de 4 min logo depois. Na primeira ocorrência o Tech Lead informou não ter executado `wsl --shutdown`; nesta não foi verificado | Causa não confirmada. Hipótese: falta de memória na VM da WSL (3 768 MB no total, `free -m`) com builds paralelos de três sessões (até 8 nós do MSBuild cada) | Repetição com `-m:2` em restore e build, com êxito (0 erros, testes 290/290). Para diagnóstico em nova ocorrência: `dmesg` e o log `MSBuild_*.failure.txt` antes de repetir |
| 6 | 2026-11-27 | O worktree `mm-senior` deixou de funcionar: `fatal: gitfile does not point to a valid repository`. Em `.git/worktrees/mm-senior` restavam só `logs`, `refs` e `ORIG_HEAD`; `HEAD`, `gitdir`, `commondir` e o índice tinham sumido. | Não confirmada. Hipótese mais provável (levantada pelo QA): a limpeza automática do git (`gc --auto` → `worktree prune`), disparada nos commits, interrompida no meio pelo bloqueio de arquivos do OneDrive. Há outras duas entradas em `.git/worktrees` com a mesma assinatura (só `logs`, `refs` e `ORIG_HEAD`): `17372-421583cc-…`, antiga, e `mm-qa-review`, que o QA removeu de propósito com `git worktree remove` e que o git não conseguiu apagar por inteiro. O aviso "error: failed to delete ... Permission denied" apareceu em vários commits da sessão. Não há configuração de `gc` no repositório (padrões) | Nenhum trabalho perdido: o branch estava publicado e a cópia limpa. A pasta foi renomeada para `mm-senior-broken-20261127` (sem apagar) e o worktree recriado com `git worktree add ../mm-senior feat/m1-steps`. `diff -rq` entre as duas pastas (sem `bin`/`obj`) mostrou só fim de linha num lock file. `git worktree prune` não foi executado, para não afetar worktrees de outros papéis. Mitigações possíveis (decisão do Tech Lead e do autor, não aplicadas): mover o repositório para fora da pasta do OneDrive ou `git config gc.worktreePruneExpire never` |
| 7 | 2026-11-27 | Recorrência do problema 6: o worktree recriado às ~09:25 apresentou o mesmo defeito minutos depois | Mesma hipótese do problema 6 (ameaça T-07, seção 9) | Nenhum trabalho perdido (último commit já estava no `main`). O worktree não foi recriado; o trabalho passou para um clone comum fora do OneDrive (seção 6.1), aprovado pelo Tech Lead. A decisão de mover o repositório principal é do autor |
| 8 | 2026-11-27 | Testes com Testcontainers não acham o Docker na WSL: `Failed to connect to Docker endpoint at 'unix:///var/run/docker.sock'`. Na distribuição, `docker` responde "could not be found in this WSL 2 distro" | O Docker Desktop (29.9.2) está ligado no Windows, mas a integração com a distribuição Ubuntu não está ativada nas configurações dele | Nenhuma configuração do Docker Desktop foi alterada. Os testes de integração rodam num contêiner do SDK 10.0.404 com o socket do Docker do Windows montado (seção 6.1). Sem Docker, fora do CI, os testes de integração são pulados (`Assert.SkipUnless`); com `CI=true` eles nunca são pulados. Defeito do próprio teste encontrado no caminho: o `PostgreSqlBuilder(...).Build()` já procura o Docker, por isso a criação do contêiner foi movida para dentro do `InitializeAsync` protegido |
| 9 | 2026-12-02 | No `docker-compose.dev.yml`, o User Service caiu na inicialização com `Connection refused` ao aplicar as migrations, embora o `user-db` estivesse "healthy" | O healthcheck `pg_isready` pelo socket Unix responde "pronto" enquanto o `docker-entrypoint` da imagem `postgres` ainda roda o servidor temporário de inicialização, que só escuta no socket. O servidor definitivo reinicia logo depois | Healthcheck por TCP (`pg_isready -h 127.0.0.1`), que só passa no servidor definitivo; `restart: on-failure` nos serviços .NET, por robustez no ambiente de desenvolvimento |
| 10 | 2026-12-02 | O healthcheck do LocalStack nunca ficava "healthy" no Compose | A imagem `localstack/localstack:2026.10.7` não tem `curl` | O script de inicialização cria `/tmp/messaging-init-done` ao terminar, e o healthcheck só testa a existência desse arquivo. O script continua sendo a única definição das filas |
| 11 | 2026-12-02 | A execução local de equivalência (4 imagens, 9 contêineres e um contêiner do SDK) foi interrompida pelo Claude Code por falta de memória do sistema; um contêiner do SDK ficou rodando depois da interrupção | A máquina de desenvolvimento não comporta essa carga junto com as demais sessões (VM do Docker com 3,68 GB) | Contêiner remanescente parado e ambiente Compose removido (`down -v`). A execução de equivalência roda num job separado do CI (`equivalence`, timeout de 45 min, decisão do Tech Lead); no computador local só sobem o ambiente e testes direcionados |
| 12 | 2026-12-02 | Job `equivalence` do PR #53 (execução 46872135940) falhou após 6m11s no primeiro `Loader.LoadAsync` (vehicle) da E2 com `57P01 terminating connection due to administrator command`; a E1 tinha rodado até o fim e o ambiente da E2 subira | O log do `vehicle-db` da E2 só mostra o ciclo normal de inicialização da imagem (servidor temporário encerrado e "ready" às 11:45:26), sem FATAL nem reinício: o servidor da E2 não derrubou conexão nenhuma. O 57P01 veio do `down -v` da E1. Como a connection string é a mesma em toda execução (mesmo host e porta), o pool do Npgsql entregou ao `Loader` da E2 uma conexão morta da E1 | Só no harness: (1) `ComposeEnvironment.DownAsync` chama `NpgsqlConnection.ClearAllPools()` depois do `down -v`, e o `UpAsync` sempre passa por ele; (2) proteção estrutural exigida pelo Supervisor: as connection strings do harness levam `Application Name=v0-<estratégia>-<n>`, novo a cada `UpAsync`, e como o Npgsql separa os pools pela connection string, uma conexão de um ambiente anterior não pode mais ser reaproveitada; (3) depois da carga, o teste confere no `pg_stat_activity` do banco do Fine Service que não há conexões com a chave de outro ambiente, e o relatório traz a linha `pool key ... (fresh)` de cada estratégia. Comparador, expectativas e tolerâncias do QA e o `Loader` do datagen não mudaram |
| 13 | 2026-12-02 | Folga pequena da E2 no critério de drenagem: no job `equivalence` do PR #53 (execução 46905265145, runner `ubuntu-24.04` do GitHub), a E2 drenou em **214,0 s** de um limite de 240 s (89%). Na mesma execução, a E1 drenou em 25,1 s e a E3 em 115,1 s. Não foi falha: as três drenaram e houve 0 achados | **O que foi medido:** só o tempo de drenagem por estratégia. A execução não registrou fila acumulada por fila ao longo do tempo nem vazão. **Onde o relógio começa:** em `StackProbes.WaitForDrainAsync`, que o `EquivalenceRunTests` chama depois que o `LoadDriver.SendAsync` termina (as 2 000 requisições `POST /intake` aceitas). O tempo de envio da carga fica fora da medição, e o que foi processado durante o envio também; a sonda consulta a cada 500 ms. **Taxas derivadas** (calculadas a partir dos números medidos, não medidas diretamente; como o numerador inclui o que foi processado durante o envio, elas superestimam a vazão dentro da janela): E2 ≈ 107 msg/s (22 920 mensagens / 214,0 s); E3 ≈ 99,6 msg/s (11 460 / 115,1 s); E1 ≈ 79,7 multas/s (2 000 / 25,1 s). **Leitura (hipótese, não comprovada):** E2 e E3 chegam a taxas por mensagem parecidas, o que sugere que o tempo é dominado pelo custo de cada mensagem (LocalStack e runner), e não por uma contenção própria da E2. O polling de 10 ms do outbox e a concorrência N dos consumidores não foram medidos separadamente | Nenhuma mudança de código nem do limite de 240 s (decisão do autor). Nenhuma instrumentação foi acrescentada. Se o autor quiser amostrar a fila acumulada por fila durante a drenagem, isso vira uma tarefa própria |

---

## 7. Estudo piloto e calibração
*Dono: QA*

*(Estrutura preparada no M1; preenchida no M7. Só entram resultados de execuções aprovadas nas validações V-01–V-10. Uma execução reprovada é registrada apenas como descartada, com o motivo.)*

### 7.1 Estudo piloto (PI1–PI8)

| Id | Data | Cenário | Configuração | Valor medido | Critério | Resultado |
|---|---|---|---|---|---|---|
| PI1 | | A | | | limites de CPU/memória aplicados (`docker inspect`, `docker stats`) | |
| PI1 | | B | | | cotas (EventBridge, API Gateway, tarefas Fargate) ≥ 1,2× a maior carga | |
| PI2 | | A | | | ALB roteia `/intake`, `/vehicles/*`, `/rentals/*`, `/users/*` | |
| PI2 | | B | | | ALB e VPC link roteiam todos os caminhos | |
| PI3 | | A | | | teto do emulador (EventBridge→SQS e ALB, sem a aplicação) ≥ 1,2× a maior carga | |
| PI3 | | B | | | teto de EventBridge→SQS e API Gateway ≥ 1,2× a maior carga | |
| PI4 | | A / B | | | C_ref = capacidade do step mais lento isolado | |
| PI5 | | A / B | | | nenhum step ocioso a 90% de C_ref com concorrência N | |
| PI6 | | A / B | | | CV de 3 execuções a 60% de C_ref por estratégia: < 5% → 6 rep.; 5–10% → 8; > 10% → investigar | |
| PI7 | | A / B | | | CPU do k6 < 70% | |
| PI8 | | A | | | quatro bancos sem swap | |
| PI8 | | B | | | RDS com CPU < 70% e latência de escrita estável a 110% de C_ref | |

### 7.2 Calibração de fidelidade (P1–P3)

10 000 amostras por sonda, a taxa baixa; fator = LocalStack ÷ AWS.

| Sonda | Data | Caminho | p50 A | p50 B | p95 A | p95 B | p99 A | p99 B | Fator p50 / p95 / p99 |
|---|---|---|---|---|---|---|---|---|---|
| P1 | | `PutEvents` → regra → SQS → `ReceiveMessage` | | | | | | | |
| P2 | | SQS direto | | | | | | | |
| P3 | | HTTP via ALB | | | | | | | |

### 7.3 Parâmetros escolhidos

| Parâmetro | Cenário A | Cenário B | Justificativa (com referência à linha de 7.1) |
|---|---|---|---|
| C_ref (multas/s) | | | |
| N (`Pipeline__Concurrency`) | | | |
| Repetições por nível | | | |

### 7.4 Execuções descartadas

| Data | Cenário | Estratégia / nível | Validação reprovada (V-xx) | Motivo |
|---|---|---|---|---|

---

## 8. Divergências em relação à metodologia do TCC
*Todos registram (somente acréscimos); Tech Lead consolida ao fim de cada marco*

O texto da metodologia do TCC não está no repositório; as divergências abaixo foram identificadas em relação às especificações de papel (`TECH_LEAD.md`, `SENIOR_DEVELOPER.md`, `QA.md`) e precisam ser **confrontadas pelo autor com o texto do TCC**.

| Id | Data / commit | Autor | O que mudou | Por quê | Impacto na validade | Situação |
|---|---|---|---|---|---|---|
| D-01 | 2026-11-26 / ADR 0010 | Tech Lead | O Step 5 (`DeadlineCheck`) calcula o prazo restante em relação ao campo `deliveredAt` do payload (instante declarado de entrega da notificação à empresa), não ao instante atual | Com o instante atual, o desfecho dependeria do tempo de espera em filas (diferente entre estratégias sob carga) e da data da execução (um `fines.jsonl` fixo passaria a gerar `Expired` com o tempo) | Aumenta a validade interna (desfecho idêntico entre estratégias e ao longo da campanha). Reduz o realismo: num sistema real o prazo seria avaliado no instante do processamento. Custo computacional do step inalterado | Aberta — confirmar com o texto do TCC |
| D-02 | 2026-11-26 / ADR 0010 | Tech Lead | A validação sintática completa do payload ocorre em `/intake`, antes de gravar `received_at`; o Step 1 (`Capture`) repete a mesma validação e verifica duplicidade e existência do tipo de infração | Payload inválido não deve entrar no pipeline nem gerar efeitos parciais (F-07); o conjunto de desfechos do Step 1 permanece `Registered`/`Duplicate` | O tempo da validação inicial fica fora da latência medida, igualmente nas três estratégias; não afeta comparações, mas o texto do TCC deve descrever onde a validação ocorre | Aberta — confirmar com o texto do TCC |
| D-03 | 2026-11-26 / ADR 0010 | Tech Lead | A composição da carga (85% dentro do prazo, 5% prazo próximo, 5% sem locação, 3% fora da frota, 2% duplicadas) não contém multas `Expired`; esse desfecho só é exercitado por testes | A composição vem da especificação; ADR 0010 apenas tornou explícito que `Expired` → `Billing` não aparece na carga | Nenhum na comparação; o caminho `Billing` não é medido | Aberta — confirmar se a metodologia prevê `Expired` na carga |
| D-01..D-03 (atualização) | 2026-11-27 | Tech Lead | Sem mudança de implementação. O Supervisor escalou D-01, D-02, D-03 e T-02 ao autor; aponta que D-02 conflita com a decisão D5 do `SUPERVISOR.md` ("Step 1 só valida e persiste"), pois a validação sintática passa a ocorrer antes de `received_at` | Até a resposta do autor, o gerador de dados (M2) não fixa os limiares dependentes destes itens (30 dias, `NearDeadline` ≤ 5 dias, presença de `Expired` na carga): ficam parametrizados e registrados por execução | Igual ao registrado em D-01 a D-03 | Escalada ao autor |
| D-04 | 2026-11-27 / `d4bc35a` | Tech Lead | O Step 3 chama o User Service só quando existe locação vigente. Chamadas HTTP por multa: 3 no caminho completo (como no TECH_LEAD §3); 2 em `NoActiveRental` sem locação; 1 em `NotInFleet`; 0 em `Duplicate` (ADR 0013 §3) | Sem locação não há condutor a consultar; uma chamada sem propósito acrescentaria processamento artificial | Nenhum na comparação: a contagem é idêntica nas três estratégias para a mesma multa. O texto do TCC deve dizer "3 por multa **completa**" | Aberta — confirmar a redação com o texto do TCC |
| D-01..D-04 (decisão do autor) | 2026-11-27 / ADR 0015 | Tech Lead | **D-01 mantida e fechada**: o Step 5 conta o prazo a partir de `deliveredAt`; o texto do TCC descreve a escolha e a perda de realismo. **D-02 resolvida pela opção B (ADR 0015)**: a validação de formato passa para dentro do Step 1, na janela medida, fiel a D5; o `/intake` só grava a multa, o payload bruto e a chave de duplicidade normalizada (ou NULL); payload inválido = defeito, sem desfecho novo. **D-03 aprovada e fechada**: carga sem `Expired`. **D-04 aceita e fechada**: o texto dirá "3 consultas HTTP por multa completa" e trará a tabela por caminho do ADR 0013 §3 | Decisões do autor (repassadas pelo Supervisor e confirmadas diretamente ao Tech Lead em 2026-11-27) | D-02 deixa de ser divergência: o tempo de validação volta a ser processamento do Step 1, igualmente nas três estratégias. Nenhum número medido muda por causa do tratamento de inválidos (a carga não os contém) | Fechadas |
| D-05 | 2026-12-01 / ADR 0016 | Tech Lead | Mudam D16 (cenário A medido em LocalStack) e D18 (calibração de fidelidade P1–P3): o cenário B (AWS real) passa a ser o caminho principal; a medição do cenário A e a calibração ficam adiadas e opcionais; o LocalStack continua em desenvolvimento e CI; nenhum host Azure será contratado | Custo e host: a máquina de desenvolvimento não serve para medir (T-07); o host A na AWS somado ao B não cabia em US$ 100; a opção Azure dependia de cota não verificada; o crédito AWS de US$ 200 cobre o B sozinho até C_ref ≈ 535 multas/s (`docs/cost/aws-budget-2026-12.md` §9) | O TCC perde, por ora, a v1 (LocalStack) e o fator de fidelidade P1–P3. A comparação E1 × E2 × E3 continua íntegra no cenário B. As regras EQ1–EQ8 não mudam | Decidida pelo autor (confirmada diretamente ao Tech Lead); texto do TCC a ajustar pelo autor |

**Consolidação do Tech Lead — fim do M1 (2026-11-27).** Abertas: D-01, D-02 e D-03, escaladas ao autor pelo Supervisor (D-02 conflita com D5, "Step 1 só valida e persiste"); até a resposta, nenhuma implementação muda e o gerador de dados (M2) parametriza os limiares afetados (ADR 0012, item 1). Nova: D-04 (chamadas HTTP nos caminhos antecipados), só de redação. Nenhuma divergência nova de desenho experimental no M1.

---

## 9. Ameaças à validade identificadas durante o desenvolvimento
*Todos registram (somente acréscimos); Tech Lead consolida ao fim de cada marco*

| Id | Data / commit | Autor | Tipo | Ameaça | Mitigação | Situação |
|---|---|---|---|---|---|---|
| T-01 | 2026-11-26 / ADR 0010 | Tech Lead | Interna | Duplicidade (R4) é decidida pela ordem de `received_at`. Se uma multa e sua duplicata chegassem com intervalo menor que a variação de ordem de chegada, a multa marcada como `Duplicate` poderia diferir entre execuções | Gerador de dados (M2) coloca a duplicata a pelo menos 1 000 posições da original no `fines.jsonl`; QA verifica no teste de equivalência | Aberta — mitigação a implementar no M2 |
| T-02 | 2026-11-26 / ADR 0010 | Tech Lead | Construto | Valores de negócio (pontos e valores do CTB, prazo de 30 dias corridos, limiar de 5 dias para `NearDeadline`, roteamento de `NearDeadline`/`Expired`) foram fixados pelo Tech Lead sem confirmação do autor | Marcados **[author review]** no ADR 0010; não alteram o custo de coordenação, apenas a distribuição de desfechos | Aberta — revisão do autor |
| T-03 | 2026-11-26 / `f37ff1d` | Tech Lead | Reprodutibilidade | GitHub Actions fixadas por tag de versão maior (`@v4`), não por SHA de commit; o comportamento do CI pode mudar sem alteração no repositório | Fixar por SHA antes da publicação do código | Aberta |
| T-04 | 2026-11-26 / `f37ff1d` | Tech Lead | Reprodutibilidade | Desenvolvimento em Windows 11 e CI em `ubuntu-24.04`; diferenças de sistema operacional podem afetar build/testes | `.gitattributes` com `eol=lf`; `InvariantGlobalization`; CI é a referência. As medições rodam em Linux (contêineres) | Monitorada |
| T-05 | 2026-11-27 / `d0f0edf` | QA | Interna (instrumento) | A-01..A-05 são verificações estáticas por padrão textual e por IL. Código que contorne os padrões de forma deliberada escaparia: chave de configuração montada por concatenação, relógio obtido por reflexão ou por SQL montado dinamicamente | Três fontes complementares (grafo, fonte, IL); self-tests com controle positivo; checklist de revisão do Tech Lead (seção 10 do `TECH_LEAD.md`); o teste de equivalência E1=E2=E3 (M4) é a defesa final para assimetrias entre estratégias | Monitorada |
| T-06 | 2026-11-27 / ADR 0013 | Tech Lead | Interna (instrumento) | Com a regra R9 original, `completed_at` seria gravado antes de `finished_at` do Step 6, reprovando a coerência temporal (V-03) de toda execução e distorcendo a decomposição processamento + coordenação (V-04, QP4). Achado independente do Tech Lead e do QA na revisão do PR #11 | ADR 0013: `completed_at = finished_at(6)` na mesma instrução, com o mesmo valor de `clock_timestamp()`; teste de integração no M3 | Mitigada no desenho; verificar no M3 |
| T-07 | 2026-11-27 | Tech Lead | Externa / construto (ambiente) | A máquina de desenvolvimento (Windows 11; WSL com 3,7 GB compartilhada por quatro sessões; VM reiniciada duas vezes sob builds paralelos; repositório dentro do OneDrive, com metadados de worktree corrompidos) não serve como hospedeira de medição do cenário A (TECH_LEAD §4; PI1, PI8) | O autor decidiu que o local de medição do cenário A será definido antes do M5; nada é medido nesta máquina até lá | Aberta — decisão do autor antes do M5 |
| T-02 (decisão do autor) | 2026-11-27 / ADR 0010 | Tech Lead | Construto | Valores de negócio aprovados pelo autor como estão no ADR 0010 (30 dias corridos; `NearDeadline` ≤ 5 dias; tabela do CTB pela Lei 13.281/2016; `NearDeadline` → `DriverNomination`; `Expired` → `Billing`); marcas **[author review]** substituídas por "aprovado pelo autor em 2026-11-27" | — | Fechada |
| T-03 (fechamento) | 2026-11-27 / (PR #23) | Tech Lead | Reprodutibilidade | Actions fixadas por SHA de commit, em versões que rodam no Node 24: `actions/checkout` v7.0.1 (`3d3c42e`), `actions/setup-dotnet` v6.1.0 (`0f4a354`), `actions/upload-artifact` v7.0.2 (`cf430e0`); cada uma publicada há mais de duas semanas | Verificado pelo CI do PR #23 sem anotação de depreciação | Fechada |
| T-08 | 2026-12-01 / ADR 0012 item 8 | Tech Lead (apontada pelo Supervisor) | Interna / construto | **Concorrência total diferente entre estratégias sob o EQ2.** O EQ2 iguala N entre o pool do E1 e os handlers simultâneos **por fila** do E2/E3 (QA.md §5, TECH_LEAD §7), e a implementação segue isso (`SemaphoreSlim(Pipeline:Concurrency)` por consumidor). Consequência: o E1 processa no máximo N multas ao mesmo tempo, mas o E2 admite até N por fila em 7 filas e o E3 até N em 6. Sob carga alta, E2/E3 podem ter até ~6× mais trabalho em paralelo, o que pode deslocar o joelho da curva (QP3) e confundir o efeito da coordenação com o efeito do paralelismo. Justificativa do desenho: cada fila do E2/E3 é um consumidor independente, como em produção, e o E1 tem um pool único, como um orquestrador síncrono real. O teto comum a todas as estratégias é o mesmo pool de conexões Npgsql e a mesma CPU do Fine Service (EQ7) | (1) O PI5 escolhe N de modo que nenhum step fique ocioso a 90% do C_ref, e o mesmo N vale nas três (EQ2). (2) O RMIT sorteia a ordem das estratégias por rodada, o que controla deriva temporal, não esta diferença. (3) O runner registra por execução a concorrência efetiva, total e por step, calculada só a partir de `processing_history` (relógio do banco): máximo e média ponderada no tempo de intervalos `[started_at, finished_at)` abertos (ADR 0012 item 8). Assim o texto pode quantificar o paralelismo efetivo de cada estratégia em cada nível de carga e separá-lo do efeito da coordenação | Aberta: medida a partir do M5; leitura do EQ2 mantida (não muda D#) |
| T-07 (atualização) | 2026-12-01 / ADR 0016 | Tech Lead | — | Com o cenário A adiado (D-05), a ameaça T-07 (máquina de desenvolvimento inadequada como host de medição) fica **sem efeito enquanto o A estiver adiado**. Volta a valer se o A for retomado | — | Sem efeito (A adiado) |

**Consolidação do Tech Lead — fim do M1 (2026-11-27).** T-01: mitigação definida (ADR 0012, item 2; ADR 0013 §2, chave normalizada gravada no `/intake` e teste de ordem invertida), a implementar no M2/M3. T-02: escalada ao autor. T-03: prazo até o fim do M2 (ressalva do Supervisor; a depreciação do Node 20 nas actions já aparece nos runs). T-04: monitorada, sem ocorrência; CI em Linux é a referência. T-05 (QA): aceita; os testes de arquitetura são uma rede de segurança, não substituem a revisão. T-06: mitigada no desenho. T-07: aberta, decisão do autor antes do M5.

---

## 10. Registro cronológico
*Todos (somente acrescentar linhas)*

| Data | Autor (papel) | O que foi feito | Commit |
|---|---|---|---|
| 2026-11-26 | Tech Lead | Leitura de `TECH_LEAD.md`, `SENIOR_DEVELOPER.md`, `QA.md`. Ambiente encontrado: apenas SDK .NET 8.0.427 (`dotnet --list-sdks`); Docker Desktop instalado mas daemon parado; sem `terraform`, `tflocal`, `k6`; repositório sem remoto | `91997d4` (base) |
| 2026-11-26 | Tech Lead | SDK .NET 10.0.404 instalado no perfil do usuário com o script oficial: `dotnet-install.ps1 -Version 10.0.404 -InstallDir %LOCALAPPDATA%\Microsoft\dotnet -NoPath` (pacote `dotnet-sdk-10.0.404-win-x64.zip`, 303 618 098 bytes). Primeira tentativa no diretório temporário da sessão falhou por caminho longo demais no Windows (`DirectoryNotFoundException` na extração) | — |
| 2026-11-26 | Tech Lead | Branch `master` renomeada para `main`; criada `chore/m0-bootstrap` | — |
| 2026-11-26 | Tech Lead | M0: solução `CoordinationStrategies.slnx`; projetos `BuildingBlocks`, `Fines.Domain`, `Fines.Application`, `Fines.Infrastructure`, `Fines.Api`, `Fines.Domain.Tests`, `Fines.Application.Tests`, `Architecture.Tests`; `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `.gitignore`, `.gitattributes`, `.github/workflows/ci.yml`; ADRs 0001–0011 | `f37ff1d` |
| 2026-11-26 | Tech Lead | Problema encontrado: com o SDK .NET 10, `dotnet test` em modo VSTest falha para projetos xUnit v3 (`Testing with VSTest target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later`). Correção: `"test": {"runner": "Microsoft.Testing.Platform"}` no `global.json` e remoção de `Microsoft.NET.Test.Sdk` e `xunit.runner.visualstudio` (ADR 0011) | `f37ff1d` |
| 2026-11-26 | Tech Lead | Problema encontrado: `dotnet format` acusou `IDE1006` que o build não acusava (severidade da regra de nomes não estava definida para o build). Correção no `.editorconfig`; verificação negativa confirmou que o build passou a falhar | `f37ff1d` |
| 2026-11-26 | Tech Lead | Verificações do M0: build 0 avisos/0 erros; testes 1/1; `format` e `restore --locked-mode` com saída 0; três verificações negativas (seção 1) | `f37ff1d` |
| 2026-11-26 | Tech Lead | Criados `docs/DEV_REPORT.md` e `docs/tasks/M1.md` (8 tarefas do Desenvolvedor Sênior, 5 do QA) | commit "docs: add development report and M1 task breakdown" (sucessor de `f37ff1d`) |
| 2026-11-26 | Tech Lead | M0 mesclado em `main` com `--no-ff` | `2f79c73` |
| 2026-11-26 | Tech Lead | Problema encontrado: após recompilação limpa no Windows, o teste A-01 falha com `FileLoadException` (0x800711C7, "Uma política de Controle de Aplicativo bloqueou este arquivo") ao carregar `Fines.Domain.dll`; Smart App Control ligado (`HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy`, `VerifiedAndReputablePolicyState = 1`). Antes do merge o mesmo teste havia passado na mesma máquina; o bloqueio é do sistema operacional, não do código. Nenhuma configuração de segurança foi alterada | — |
| 2026-11-26 | Tech Lead | Contorno de verificação: SDK 10.0.404 instalado na WSL Ubuntu (`dotnet-install.sh --version 10.0.404 --install-dir ~/.dotnet`); clone limpo de `main` em `~/mm-ci`; passos do `ci.yml` executados com `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` (WSL sem `libicu`): restore, format e build sem erros; testes 1/1 aprovados | `2f79c73` |
| 2026-11-27 | Senior Dev | M1-SD-02 (TDD): `LicensePlate`, `InfractionNotice`, `Severity`, `SeverityPolicy`, `InfractionType` (ADR 0010, R1, R3, R5); 96 testes unitários em `tests/Fines.Domain.Tests/Unit/`; `--ignore-exit-code 8` removido de `Fines.Domain.Tests.csproj`. Verificação na WSL (seção 6.1): `dotnet format --verify-no-changes` saída 0; `dotnet test -c Release` total 97, falhas 0; build Windows 0 erros. Seções 3.1.1, 6.1, 6.4 e 6.6 preenchidas. Branch `feat/m1-value-objects` | `6f9ef1d` |
| 2026-11-27 | Tech Lead | Revisão de M1-SD-02 (`feat/m1-value-objects`): clone limpo na WSL de `91a7b1f`, restore/format/build sem erros, testes 97/97 aprovados; mesclado com `--no-ff`. Decisões locais aceitas e registradas como esclarecimentos no ADR 0010. Ajustes pedidos para a próxima branch: âncora `\z` em vez de `$` nas regex; `Fine.Receive` deve rejeitar `default(LicensePlate)` | `c5daf11` |
| 2026-11-27 | Tech Lead | Primeira tentativa de `gh auth login --web` falhou por timeout de rede (`wsarecv`) na troca do código por token; repositório remoto ainda não criado | — |
| 2026-11-26 | QA | Leitura de `QA.md`, `TECH_LEAD.md`, `SENIOR_DEVELOPER.md`. Achados levados ao Tech Lead antes do M0: SDK .NET 10 ausente (QA-001); FluentAssertions ≥ 8 com licença comercial (QA-002) | — |
| 2026-11-26 | QA | M1-QA-01: suíte de arquitetura A-01..A-05 em `tests/Architecture.Tests` (grafo de projetos, fonte sem comentários, IL via NetArchTest) com 74 self-tests. Worktree `../mm-qa`, branch `test/m1-architecture` | `d0f0edf` |
| 2026-11-27 | QA | Passos do `ci.yml` em clone limpo na WSL: restore, format e build sem erros; testes 86/86 | `d0f0edf` |
| 2026-11-27 | QA | Reprovação por violação deliberada de cada teste A-01..A-05 no repositório real (13 execuções, tabela na seção 5.2) | `d0f0edf` |
| 2026-11-27 | QA | M1-QA-03: teste de `coverlet.MTP` 10.1.1 (MIT) num clone descartável na WSL: integra ao Microsoft.Testing.Platform 2.5.2 sem alterar a versão resolvida; gera Cobertura por projeto de teste. Proposta enviada ao Tech Lead; nada adicionado ao repositório | — |
| 2026-11-27 | QA | Seções 5 (inventário, evidências, casos F-08) e 7 (estrutura de PI1–PI8, P1–P3, parâmetros, descartes); acréscimos em 4 (EQ1/A-03) e 9 (T-05) | este commit |
| 2026-11-27 | QA | Branch `test/m1-architecture` rebaseada sobre `main` (`3c091c3`, após M1-SD-02). `d0f0edf` passou a ser `c99a189`, com conteúdo idêntico em `tests/Architecture.Tests`. As evidências acima citam `d0f0edf` porque foram produzidas nele; os passos do CI foram repetidos no topo rebaseado (seção 5.3) | `c99a189` |
| 2026-11-27 | Tech Lead | Revisão de M1-QA-01 (`test/m1-architecture`, cabeça `989a27e`, rebaseada pelo QA sobre `3c091c3` durante a revisão; `tests/Architecture.Tests` idêntico ao da cabeça anterior `804d54c`). Mesclado com `--no-ff`. Clone limpo de `main` na WSL: restore, format e build sem erros; testes 182/182 aprovados (A-01..A-05 avaliados já sobre o código de domínio de M1-SD-02) | `92475fb` |
| 2026-11-27 | Tech Lead | M1-QA-03 aprovado: `coverlet.MTP` 10.1.1 (MIT) e `dotnet-reportgenerator-globaltool` 5.6.1 (Apache-2.0, ferramenta local); `Microsoft.Testing.Extensions.CodeCoverage` 18.12.0 rejeitado (licença em arquivo, não expressão OSI; ADR 0011) | — |
| 2026-11-27 | Senior Dev | M1-SD-03 (TDD): `DeadlinePolicy`, enums de desfecho dos 6 steps e entidade `Fine` (ADR 0010, R4–R8, R11); 60 testes novos (`DeadlinePolicyTests` 8, `FineTests` 52). Ajustes pedidos na revisão da SD-02: âncora `\z` nas três regex, com teste de regressão (`cb8caa5`), e rejeição de `default(LicensePlate)` em `Fine.Receive`. Branch `feat/m1-fine-entity`, rebaseada sobre `main` (`3c091c3`). Verificação na WSL: `format` saída 0; testes total 158, falhas 0. Seção 3.1.2 preenchida | `4f4a82e`, `cb8caa5` |
| 2026-11-27 | Tech Lead | Revisão de M1-SD-03 (`feat/m1-fine-entity`): `DeadlinePolicy`, enums de desfecho, entidade `Fine`; âncoras `\z`; rejeição de `default(LicensePlate)`. Cinco decisões de API aceitas (esclarecimentos no ADR 0010). Conflito no §10 resolvido mantendo todas as linhas. Clone limpo de `main` na WSL: restore, format e build sem erros; testes 243/243 aprovados | `472efd2` |
| 2026-11-27 | Tech Lead | Correção: o "log que sumiu do `/tmp`" (linha de M1-QA-01) provavelmente não foi apagado por outra sessão; outros comandos do mesmo script falharam com opções corrompidas (`uptime -p`, `head -20`), indicando corrupção de caracteres na passagem PowerShell → WSL do meu script. Causa não confirmada | — |
| 2026-11-27 | Tech Lead | Repositório privado `ericarnou-ufabc/tcc-coordination-strategies` criado; `main` enviada. **Critério de aceite do M0 verificado:** PR #1 (commit vazio, `3859af0`) com CI `success` em 44 s (run 45933470405, 2026-11-27T03:19:13Z–03:20:02Z, `ubuntu-24.04`): build 0 avisos/0 erros, testes 243/243. Nenhum aviso `NETSDK1188` no runner (confirma que vinham do modo invariante da WSL) | `3859af0` |
| 2026-11-27 | Tech Lead | Revisão de M1-SD-04/SD-05 (`feat/m1-pipeline-ports`): assinaturas das portas aceitas; mesclado; clone limpo na WSL com script em arquivo (sem passar pelo PowerShell; logs preservados, confirmando a hipótese de corrupção de caracteres): testes 271/271 | `52e3418` |
| 2026-11-27 | Tech Lead | Defeito encontrado (relatado pelo Desenvolvedor Sênior): o lock file de `Fines.Domain` e os 5 lock files que dependem dele mantinham a entrada de projeto `BuildingBlocks` deixada pela verificação negativa do M0 (`f37ff1d`). `dotnet restore --locked-mode` não valida entradas de projeto, só de pacote. Correção: lock files regenerados (`dotnet restore --force-evaluate`) e novo passo no CI que regenera e exige `git diff --exit-code` nos lock files. Na WSL: com a `main` antiga o passo falha (5 arquivos diferentes); com a correção passa | (PR #2) |
| 2026-11-27 | Tech Lead | ADR 0010: esclarecimento sobre a validação do Step 1 (validador síncrono só de formato; existência do código de infração verificada no handler; `CaptureCommand` com o payload bruto) | (PR #2) |
| 2026-11-27 | QA | M1-QA-02: 109 testes de aceitação (F-01..F-07, F-09, limites de R6, tabela R8, R11) em `tests/Fines.Domain.Tests/Acceptance`, com sensibilidade a 5 erros de regra introduzidos (seção 5.2). M1-QA-04: revisão pós-merge de M1-SD-02/03; QA-004 confirmado e corrigido, QA-005 e QA-006 registrados. Branch `test/m1-acceptance` | `187350c` |
| 2026-11-27 | Tech Lead | Revisão de M1-QA-02 (`test/m1-acceptance`, cabeça `c732728`): 109 testes de aceitação só em `tests/Fines.Domain.Tests/Acceptance/`; oráculo do F-09 conferido à mão por amostragem (3 produtos); limites do R6 nos dois lados de cada fronteira. Achados QA-004 (corrigido em M1-SD-03), QA-005 (sem ação) e QA-006 (refutado) aceitos. Mesclado via PR | (PR #3) |
| 2026-11-27 | Tech Lead | `docs/tasks/M1.md` atualizado: fluxo por PR no GitHub (rebase sobre `origin/main`, CI verde, lock files regenerados), `-m:2` no build da WSL (VM de 3,7 GB reiniciou duas vezes com builds paralelos das três sessões, relatado pelo Desenvolvedor Sênior), scripts em arquivo em vez de texto passado pelo PowerShell. Revisão do PR #4 (M1-SD-01): aprovado no conteúdo, bloqueado por conflito com `main` (CI não executou) | (PR #5) |
| 2026-11-27 | Senior Dev | M1-SD-04 e M1-SD-05 registradas (seções 3.2.1 e 3.2.2); mescladas pelo Tech Lead em `52e3418` | `9bc0d68`, `dfc7dc2` |
| 2026-11-27 | Senior Dev | M1-SD-01 (TDD): despachante com registro explícito, decorators de log (só `Debug`) e validação, `JsonDefaults.Options` único (EQ3); `FluentValidation` 12.2.0 e `Microsoft.Extensions.*` 10.0.15 adicionados; lock files regenerados sobre os do `main` (a entrada antiga `buildingblocks` do lock do `Fines.Domain` já havia sido corrigida no PR #2). Ajuste pedido na revisão da SD-04: `nameof` em `StepTransition`. Decisão do Tech Lead sobre o Step 1 registrada em 3.2.4. Branch `feat/m1-dispatcher` rebaseada sobre `b568751`. Verificação em clone limpo na WSL após o rebase (`14d9551`): locks atualizados (`restore --force-evaluate` sem diferenças), `format` saída 0, build 0 erros, testes total 399, falhas 0 (inclui os testes de aceitação do QA) | `214eca3`, `46461c1` |
| 2026-11-27 | QA | M1-QA-03: `coverlet.MTP` 10.1.1 e ReportGenerator 5.6.1 (ferramenta local); passos de cobertura no `ci.yml` depois do build, com resumo no job e artefato `coverage-report`, sem limite mínimo. Branch reconstruída sobre `a01126d`, com os lock files dos projetos de teste regenerados. Passos do CI reproduzidos em clone limpo na WSL, incluindo a verificação de lock files: 380/380; 97,9% de linhas, 100% de ramos. QA-007 registrado como corrigido pelo PR #2 | `7a8f2d0` |
| 2026-11-27 | QA | PR #6 aberto (com autorização do autor). GitHub Actions, execução `45995379463`, em `f4afd45`: todos os passos com sucesso; 380/380; 97,9% de linhas e 100% de ramos, idêntico à reprodução local. Resumo de cobertura colado no PR | `f4afd45` |
| 2026-11-27 | Tech Lead | Revisão de M1-QA-03 (PR #6, cabeça `2bd92ad`): `coverlet.MTP` 10.1.1 e ReportGenerator 5.6.1, relatório no CI sem meta mínima; execução do GitHub 45995379463 em `f4afd45` com sucesso (linhas 97,9% = 187/191, ramos 100% = 116/116). Conflito no §10 com o PR #5 resolvido mantendo todas as linhas; mesclado via PR #7 | (PR #7) |
| 2026-11-27 | Tech Lead | Supervisão do M0 recebida: aprovado com ressalvas. Seção 1 consolidada (M0 aceito; estado do M1). T-03 com prazo até o fim do M2 | (PR #8) |
| 2026-11-27 | Tech Lead | Erro de processo: `SUPERVISOR.md`, arquivo não rastreado deixado pelo autor na pasta de trabalho, foi incluído por `git add -A` no merge `703c34d` (PR #7) sem revisão prévia e enviado ao repositório privado. O arquivo foi lido depois; a decisão de mantê-lo ou removê-lo ficou com o autor. A partir de agora, o Tech Lead adiciona caminhos explícitos em vez de `git add -A` | `703c34d` |
| 2026-11-27 | Tech Lead | ADR 0012: critérios de aceite levados para M2 (datagen parametrizado nos limiares escalados; duplicatas ≥ 1 000 posições), M3 (teste de arquitetura de tabela de transição única, com verificação negativa; desfechos antecipados → Routing em E1) e M4 (equivalência E1=E2=E3 incluindo o conjunto de steps por multa; contagem de mensagens). Pedido do Supervisor | (PR #9) |
| 2026-11-27 | Tech Lead | Correção do ADR 0012, item 7 (apontada pelo Supervisor): a contagem de E3 é 1 × steps executados (o `FineReceived` já é a mensagem do Step 1; o Routing não publica), coerente com D11 (E3 = 6 + 6 no caminho completo). Tabela por caminho (completo 12/6; `Duplicate` 4/2; `NotInFleet` 6/3; `NoActiveRental` 8/4) e teste exigido no M4 | (PR #10) |
| 2026-11-27 | Tech Lead | Decisões do autor: local das medições do cenário A **ainda não definido** (decidir antes do M5; até lá nada é medido nesta máquina); `SUPERVISOR.md` mantido no repositório | — |
| 2026-11-27 | Senior Dev | M1-SD-06 (TDD): `FineIntake`, `FineIntakeValidator`, os seis pares command/validator/handler, as portas `IFineIntakeReader` e `IFineRepository.Register` (opção A do Tech Lead), `AddPipelineSteps()`, e três métodos novos no domínio (`IsValidIssuingAuthority`, `IsValidNoticeNumber`, `IsValidCode`) para que cada regra de formato exista num lugar só. Seção 3.2.5 | `3ff8f4a`, `917eb84`, `881ca84` |
| 2026-11-27 | Senior Dev | M1-SD-07: confirmado que não resta `--ignore-exit-code 8` em nenhum `.csproj`. Cobertura em clone limpo de `0f2c597` na WSL (comando da seção 5.4; locks atualizados, `format` saída 0, build 0 erros; código igual ao de `881ca84`): 482/482 testes; ramos 100% (148/148); linhas 98,9% (376/380), com 100% em `Fines.Domain`, `Fines.Application` e `BuildingBlocks`; `Fines.Api` 0% (4 linhas de `Program.cs`). Seção 3.2.6. Branch `feat/m1-steps`, rebaseada sobre `2e8f889` | `881ca84` |
| 2026-11-27 | Senior Dev | M1-SD-06 (TDD): `FineIntake`, `FineIntakeValidator`, os seis pares command/validator/handler, as portas `IFineIntakeReader` e `IFineRepository.Register` (opção A do Tech Lead), `AddPipelineSteps()`, e três métodos novos no domínio (`IsValidIssuingAuthority`, `IsValidNoticeNumber`, `IsValidCode`) para que cada regra de formato exista num lugar só. Seção 3.2.5 | `3ff8f4a`, `917eb84`, `881ca84` |
| 2026-11-27 | Senior Dev | M1-SD-07: confirmado que não resta `--ignore-exit-code 8` em nenhum `.csproj`. Cobertura em clone limpo de `0f2c597` na WSL (comando da seção 5.4; locks atualizados, `format` saída 0, build 0 erros): 482/482 testes; ramos 100% (148/148); linhas 98,9% (376/380), com 100% em `Fines.Domain`, `Fines.Application` e `BuildingBlocks`; `Fines.Api` 0% (4 linhas de `Program.cs`). Seção 3.2.6. Branch `feat/m1-steps`, rebaseada sobre `19d0109` | `881ca84` |
| 2026-11-27 | Tech Lead | Revisão de M1-SD-06/07/08 (PR #11): aprovado e mesclado (`d4bc35a`); CI do GitHub verde; números do Desenvolvedor Sênior em clone limpo: testes 482/482, linhas 98,9% (376/380), ramos 100% (148/148). ADR 0013: `completed_at` = `finished_at(6)` na mesma instrução (substitui ADR 0010 R9; garante V-03/V-04); chave de duplicidade gravada no `/intake`, com teste de ordem invertida no M3; tabela de contagens por caminho (HTTP, publicações, entregas, mensagens na rede). §4: unidade do TCC para mensagens (pedido do Supervisor) | (PR #12) |
| 2026-11-27 | Senior Dev | Revisão do QA no PR #11: aprovado. Acrescentados os dois casos pedidos (instantes em fusos diferentes; paridade validador/domínio); 495 testes, 0 falhas. Registrado o incidente do worktree (seção 6.6, problema 6) | `0d4e380` |
| 2026-11-27 | Tech Lead | Gate de cobertura no CI (PR #13, `66c4ce3`): `tools/ci/coverage_gate.py` sobre o relatório mesclado (os limites do coverlet valem por projeto de teste, e o `Architecture.Tests` carrega todas as assemblies). Verificação local (WSL): relatório real → saída 0; cópias adulteradas (ramos 98%, linhas 85%, pacote ausente) → saída 1; arquivo ilegível → saída 2. Verificação no GitHub: PR #14 com ramo não testado em `Fines.Domain` reprovou no passo "Coverage gate" (run 45998864861) e foi fechado sem merge | `66c4ce3` |
| 2026-11-27 | Tech Lead | PR #15 (casos da revisão do QA para `FineIntakeValidator`: paridade validador × `Fine.Receive`; instantes em fusos diferentes) mesclado. O CI não tinha disparado (a branch foi apagada e recriada); PR fechado e reaberto para disparar o evento `pull_request`; run 45999214854 com sucesso | `bc18775` |
| 2026-11-27 | Tech Lead | Fechamento do M1: seções 1, 4 (desfecho × step → teste; tabela de transição única), 8 (D-04; consolidação) e 9 (T-06, T-07; consolidação) atualizadas; relatório do marco enviado ao Supervisor | (PR #16) |
| 2026-11-27 | QA | M1-QA-04: revisão do PR #11 (M1-SD-06/07, `2b8228f`). Aprovado para o M1; replay limpo na WSL com 482/482 testes, 98,9% de linhas e 100% de ramos, igual ao relatado pelo Sênior. Dois problemas de desenho para o M3 (QA-008), resolvidos pelo ADR 0013. Dois casos de validador enviados ao Sênior e incorporados no PR #15 (deslocamentos UTC; paridade validador → `Fine.Receive`) | PR #11, #12, #15 |
| 2026-11-27 | QA | Conferência da tabela desfecho × step → teste da seção 4 (22 testes distintos verificados, uma ressalva). Achados QA-009 (contagem de E3 no `QA.md` §5) e QA-010 (granularidade do gate de cobertura) | `0fa7b8c` |
| 2026-11-27 | Tech Lead | Supervisão do M1: **aprovado com ressalvas** (M3: remover `MarkCompletedAsync` da porta e testar `completed_at = finished_at(6)` com igualdade exata; M3: `Fines.Api` no gate de cobertura; M2: variante de `NoActiveRental` parametrizada no datagen; M2: T-03). Ressalvas de M3 registradas no ADR 0013; `docs/tasks/M2.md` criado (6 tarefas do Desenvolvedor Sênior, 5 do QA, 3 do Tech Lead), com a especificação do gerador de dados (parâmetros escalados ao autor, `--no-rental-variant` com padrão `no-rental` = 2 chamadas HTTP, duplicatas ≥ 1 000 posições, determinismo e manifesto com SHA-256) | (PR #17) |
| 2026-11-27 | Tech Lead | Plano do M2 aprovado pelo Supervisor, com duas observações incorporadas ao `docs/tasks/M2.md`: identidade da carga (EQ8) = SHA-256 dos cinco arquivos de dados, não do manifesto (que contém o commit do gerador); "sem mock fora dos testes" estendido à composição (DI e `appsettings`) na M2-QA-01. M2-TL-02 inclui o gate por namespace de `Fines.Application.Steps` (QA-010) | (PR #20) |
| 2026-11-27 | Tech Lead | ADR 0014 (proposta do QA): locações sobrepostas rejeitadas pelo banco (`btree_gist` + `EXCLUDE ... tstzrange(start_at, end_at, '[)')`); consulta de locação vigente com `ORDER BY start_at DESC, id LIMIT 1`; datagen sem sobreposição. Motivo: com sobreposição, o `DriverId` do Step 3 deixaria de ser determinístico (EQ8, equivalência) | (PR #21) |
| 2026-11-27 | Tech Lead | Decisões do autor (repassadas pelo Supervisor; confirmadas diretamente pelo autor ao Tech Lead): D-01 mantida, D-03 e T-02 aprovadas, D-04 aceita, D-02 pela opção B, payload inválido tratado como defeito (sem desfecho novo). ADR 0015: validação de formato dentro do Step 1 (substitui ADR 0010 R2; emenda ADR 0013 §2); `/intake` grava chave de duplicidade normalizada ou NULL, sem rejeitar; critérios novos para M3/M4. ADR 0010: marcas **[author review]** substituídas. §8 e §9: D-01..D-04 e T-02 fechadas | (PR #22) |
| 2026-11-27 | Tech Lead | Ambiente: o autor ligou o Docker Desktop (informado pelo Supervisor); Testcontainers e o Compose de desenvolvimento podem rodar localmente; o CI do GitHub continua sendo a referência | — |
| 2026-11-27 | QA | QA-009 fechado: texto do `QA.md` §5 sobre contagem de mensagens corrigido (E2 = 2 publicações e 2 entregas por step executado; E3 = 1 e 1, com o evento inicial contando como o do Step 1 e sem publicação no Step 6), com o texto aprovado pelo autor e conferido contra o ADR 0013 §3 | branch `docs/qa-md-message-counts` |
| 2026-11-27 | Tech Lead | ADR 0015 e T-03 aceitos pelo Supervisor. Critério do M5 acrescentado ao ADR 0015: a V-01 do runner reprova a execução se, após a drenagem, alguma multa recebida não tiver `processing_history` do step 1 ou alguma DLQ tiver mensagem (o tratamento do defeito difere entre E1 e E2/E3, o que só é aceitável porque não ocorre em execução medida) | (PR #24) |
| 2026-11-28 | Tech Lead | Erro de processo: ao mesclar o meu PR do critério da V-01, usei o número 24 supondo que seria o dele; o PR recebeu o número 25, e o comando mesclou o PR #24 do QA (QA.md §5, QA-009) sem revisão prévia do Tech Lead. Revisão feita depois do merge: diff igual à redação aprovada pelo autor, 2 arquivos, CI verde (run da cabeça `d92bb94`); nenhuma reversão necessária. A partir de agora o Tech Lead mescla pelo nome da branch, não por número presumido | `416d4b3` |
| 2026-11-28 | Tech Lead | Correção de rastreabilidade (apontada pelo Supervisor): a linha de 2026-11-27 "ADR 0015 e T-03 aceitos pelo Supervisor. Critério do M5..." cita "(PR #24)"; o critério está no **PR #25** (merge `bafef94`). Auditoria das demais referências "(PR #N)" do Tech Lead na §10 contra os títulos dos PRs no GitHub: nenhuma outra divergência | `bafef94` |
| 2026-11-27 | QA | M2-QA-01, parte genérica: regras D8 (sem dublês de teste em produção: tipos, composição e configuração, pacotes) e A-05 ampliado para `src/**`. Cada regra nova reprovou na sua violação deliberada (seção 5.2). Replay limpo na WSL: 515/515. A partir daqui o QA trabalha num clone fora do OneDrive (`C:\Users\dudxs\dev\mm-qa`), por causa da T-07 | `52552b2` |
| 2026-11-27 | Senior Dev | M2-SD-04 (TDD): `tools/datagen` com `generate` e `load` conforme `docs/tasks/M2.md` (seção 3.7); `tests/Shared/TestImages.cs` fixa `postgres:17.11`; pacotes `Npgsql` 10.0.4 e `Testcontainers.PostgreSql` 4.17.0. Medido: 116/116 testes do datagen com integração em PostgreSQL real; geração no tamanho padrão com 100 000 multas em 1,10 s, byte a byte idêntica em duas execuções. Ambiente: clone fora do OneDrive e testes de integração num contêiner do SDK (seções 6.1, 6.4, 6.6 problemas 7 e 8). Branch `feat/m2-datagen` | `888fcf5`…`53f0447` |
| 2026-11-28 | Tech Lead | Pedido do autor (via Supervisor): priorizar uma v0 com menos rigor de processo. `docs/tasks/V0.md`: E1/E2/E3 de ponta a ponta no Compose de desenvolvimento (4 PostgreSQL 17.11, LocalStack 2026.10.7, auxiliares, Fine Service), equivalência E1=E2=E3 em 1 000 multas e contagens do ADR 0013; 4 fatias (auxiliares; persistência + E1; mensageria + E2 + E3; equivalência + Compose); regras de validade mantidas; reduções de processo. Datagen mesclado (PR #29, substitui #28; CI 631/631, 0 pulados) | (docs/v0-plan) |
| 2026-11-28 | Tech Lead | Gate de cobertura estendido (PR #31): `datagen` ≥ 90% de linhas e namespace `Fines.Application.Steps.*` ≥ 90% (QA-010); CI 46096242861 com tudo aprovado (`datagen` 99,24%; Steps 232/232); caso negativo local: linhas de Steps zeradas → reprova (saída 1). Plano da v0 aprovado pelo Supervisor; `V0.md` recebe a regra de fonte única das filas (script do LocalStack removido no M5) e a nota de que a referência dos testes é o CI | (docs/v0-notes) |
| 2026-11-28 | Tech Lead | Contratos do teste de equivalência (propostos pelo QA) no `V0.md`: correlação por `line_no` com `fineId` no corpo do 202; `step` int e `outcome` texto; `fine_id` em `outbox`/`inbox`; contagem HTTP por contador em memória nos auxiliares (`GET /internal/request-counts`, sem pacote novo, em vez do exportador OpenTelemetry proposto); critério de drenagem com DLQs vazias; V-03 com igualdade exata `finished_at(6) = completed_at` | (docs/v0-equivalence-contracts) |
| 2026-11-27 | QA | M2-QA-04: `tests/Datagen.AcceptanceTests` (32 testes: determinismo EQ8, composição por oráculo independente, garantias de geração, integridade dos dados de referência) e etapa "Datagen determinism" no CI (duas vezes com a mesma semente, uma com outra, cinco arquivos de dados). Sete erros introduzidos no gerador foram todos detectados (seção 5.2) | `de654ba` |
| 2026-11-28 | QA | Hashes da etapa "Datagen determinism" no GitHub Actions (execução `46097008736`) conferidos contra os da WSL local na seção 5.2: os 10 coincidem (duas sementes × cinco arquivos de dados) | `46097008736` |
| 2026-11-28 | Tech Lead | Achado do QA: a carga de 1 000 multas da v0 não pode ser gerada (duplicatas precisam de ≥ 1 000 posições antes; ADR 0012 item 2). Carga da v0 redefinida: `--seed 20261127 --fines 2000 --no-rental-variant mixed:0.5` (1 800 completas, 40 duplicadas, 60 fora da frota, 100 sem locação divididas entre sem locação vigente e locação sem condutor), a mesma localmente e no CI; tempo limite de drenagem 240 s. A campanha mantém a variante padrão | (docs/v0-load-size) |
| 2026-11-28 | Senior Dev | v0 fatia 1: serviços Vehicle, Rental e User (bancos próprios, migrations do `dotnet ef` com a restrição do ADR 0014, endpoints de leitura, `/health`, contador `GET /internal/request-counts`) e clientes HTTP do Fine Service (`Fines.Infrastructure/Clients`). Seções 3.5, 3.6.1 e 6.4. Após o rebase sobre `7bbad7b`: clone limpo na WSL com locks atualizados, `format` saída 0, build 0 erros; suíte completa no contêiner do SDK com `CI=true`: 721/721, 0 pulados (integração em PostgreSQL real, dados carregados pelo `datagen load`) | `757d482`, `05fd51f`, `3c67ea3`, `4b61024` |
| 2026-11-28 | Tech Lead | Fatia 1 da v0 (PR #38, `fdf24ac`) revisada e mesclada: auxiliares com banco próprio, R7 em SQL com `ORDER BY start_at DESC, id`, constraint do ADR 0014 na migration, contador de requisições sem lock, clientes com timeout de 5 s; CI 721/721, 0 pulados. Cobertura (PR #39): inclusões do coverlet para as assemblies novas; gate ≥ 90% de linhas para `Vehicles.Api` (96,30%), `Rentals.Api` (96,60%), `Users.Api` (95,51%), `BuildingBlocks.Web` e `Fines.Infrastructure` (100%); domínios dos auxiliares fora do gate (classes só de dados, nunca instanciadas: 0%) | (ci/coverage-aux-services) |
| 2026-12-01 | Senior Dev | v0 fatia 2: persistência do Fine Service (`FinesDbContext`, migration do `dotnet ef`, `FineSnapshot`/`Restore`), `StepExecutor` com `completed_at = finished_at(6)` num único comando, `MarkCompletedAsync` removido da porta, `OrchestrationState`, E1 (`SyncOrchestrator`), `/intake` conforme o ADR 0015 e os contratos do V0.md, composição por `STRATEGY`, teste de arquitetura do ADR 0012 item 3. Seções 3.3.1, 3.6.2 e 6.4. Suíte completa no contêiner do SDK com `CI=true`, em `adf7d68`: 775/775, 0 pulados. A medição de cobertura local foi interrompida por falta de memória do sistema; os números vêm do CI do PR | `9e5601a`, `ed859e2`, `3517bb8`, `adf7d68` |
| 2026-12-01 | Tech Lead | Fatia 2 da v0 (PR #40, `995db70`) revisada por amostragem e mesclada: `StepExecutor` com `started_at`, handler e `finished_at` numa transação e `completed_at = finished_at(6)` numa instrução CTE; nenhum relógio fora do banco; `STRATEGY` só na composição; E1 com `StepTransition.Next` e N = `Pipeline:Concurrency`; `MarkCompletedAsync` removido; critérios do ADR 0015 cobertos. CI 46779847415: 775/775, 0 pulados. `Fines.Api` (98,04%) entra no gate a ≥ 90% de linhas. LocalStack 2026.10.7 confirmado exigindo `LOCALSTACK_AUTH_TOKEN` (teste sem token: "License activation failed ... Localstack has quit"); secret criado no GitHub pelo autor em 2026-12-02T00:31:03Z (conferido pelo Supervisor) | (ci/gate-fines-api) |
| 2026-12-01 | Tech Lead | Evidência da execução do E1 (pedido do Supervisor): teste de integração `tests/Fines.IntegrationTests/E1Tests.cs` com o fixture `FineStackFixture` (`GeneratorOptions(Seed: 11, Fines: 1100)`, `NoRentalVariant.Mixed(0.5m)`; PostgreSQL real via Testcontainers; 1 100 multas pelo `/intake`, `STRATEGY=E1`). Comando: `dotnet test -c Release` (passo "Test (with coverage)" do CI). Consulta V-03 no teste `V03_instants_are_ordered_without_nulls_and_completed_at_equals_finished_at_of_step_6`: contagem de violações (NULL, `started_at > finished_at`, `received_at > started_at(1)`, `finished_at(n-1) > started_at(n)`, `finished_at(6) ≠ completed_at`) exigida = 0, e 1 100 multas com `completed_at = finished_at(6)`. Resultado: run 46779847415 do CI no commit da cabeça do PR #40, 775/775, 0 falhas, 0 pulados (o teste executou e passou). A prova formal continua sendo a equivalência da fatia 4 | `995db70` |
| 2026-12-01 | Tech Lead | Orçamento AWS (pedido do autor via Supervisor) em `docs/cost/aws-budget-2026-12.md`: preços oficiais com data (dados da página de preços do EC2 e Price List API para RDS, Fargate, ALB, API Gateway, EventBridge, SQS, VPC, CloudWatch e EBS); host do cenário A proposto: m7g.8xlarge (US$ 1,3056/h); total A + B + sondas ≈ US$ 104 / 118 / 147 para C_ref = 50 / 100 / 200 multas/s, acima de US$ 100; cortes C1–C6 sem mudar o D19 (≈ US$ 30) cabem só com C_ref < ~140/s; restrições da conta (plano, crédito, cotas) não verificadas por falta de credenciais | (docs/aws-budget) |
| 2026-12-01 | Tech Lead | `docs/cost` §8 (pedido do Supervisor): host A fora da AWS. O Student Pack atual não tem crédito da DigitalOcean; o Azure for Students dá US$ 100 por 12 meses sem cartão, o que cobre as 36 h numa D32s v5 (US$ 1,536/h) ou F32s v2 (US$ 1,353/h), preços da Azure Retail Prices API. A cota de vCPU da assinatura de estudante não está documentada nas páginas lidas e precisa ser verificada pelo autor. Efeito na validade: o fator P1–P3 compara o emulado com o real e vale para o host usado, cujo tipo exato deve ser registrado; SMT aumenta a variabilidade, medida pelo PI6 | (docs/aws-budget-host-a-alternatives) |
| 2026-12-02 | Senior Dev | v0 fatia 3a: envelope e `detail-type` das mensagens, script de inicialização do LocalStack (única definição das filas, bloco de atributos único, regras por `detail-type`), `outbox`/`inbox` (migration do `dotnet ef`), `OutboxEventPublisher`, `OutboxPublisher`, `Inbox`, `SqsConsumer<THandler>`, `MessagingOptions`; `ci.yml` expõe o secret `LOCALSTACK_AUTH_TOKEN` ao passo de testes. Seções 3.4 e 6.4. Medido no contêiner do SDK com `CI=true`, contra `localstack/localstack:2026.10.7` e `postgres:17.11`: topologia 33/33, componentes 5/5. Restante da suíte na WSL: 820 testes no total, 0 falhas, 89 pulados (os que precisam de Docker); a suíte completa com Docker roda no CI | `c614ef8`, `2d3278e`, `b3f94d2` |
| 2026-12-01 | Tech Lead | Fatia 3a da v0 (PR #45) revisada por amostragem e mesclada. EQ5/EQ6: uma função `create_queue` com um único bloco de atributos para todas as filas de E2/E3 (script de init do LocalStack, única definição); regras por `source` + `detail-type`; um `MessagingOptions` (`Outbox:PollingInterval`, lote 10, N = `Pipeline:Concurrency`); `FOR UPDATE SKIP LOCKED`; um `SqsConsumer` genérico. Secret `LOCALSTACK_AUTH_TOKEN` usado no passo de testes do CI. A primeira run (46784241247) foi bloqueada pelo gate (`Fines.Application` ramos 96,88%); depois da correção, run 46785307157 em `f25aeb4`: 825/825, 0 pulados, LocalStack real no CI, gate aprovado | (PR #45) |
| 2026-12-01 | Tech Lead | Decisão do autor (repassada pelo Supervisor; confirmada diretamente ao Tech Lead): cenário B como caminho principal com US$ 200 de crédito AWS; cenário A e P1–P3 adiados e opcionais. ADR 0016; D-05 (§8); T-07 sem efeito (§9); plano em `docs/tasks/PLAN.md` (CÓDIGO → INFRAESTRUTURA → TESTE); `docs/cost` §8 (Azure) marcado como não adotado e §9 com o B sozinho: ≈ US$ 60 / 74 / 103 para C_ref = 50 / 100 / 200, cabendo em US$ 200 até ≈ 535 multas/s. EQ6: o módulo Terraform `messaging` será a única definição de filas, aplicado também ao LocalStack via `tflocal`; o script de init sai no mesmo PR | (docs/adr-0016-scenario-b-first) |
| 2026-12-01 | Tech Lead | ADR 0016, D-05 e PLAN.md aceitos pelo Supervisor. Regras da fase 2 acrescentadas ao `PLAN.md`: AWS Budget como recurso `aws_budgets_budget` no Terraform (sem apply sem alerta; smoke S-07); D17 como blocos `validation` (uma AZ, sem Spot, sem autoscaling, sem classes burstable), reprovando no `terraform plan` | (docs/plan-phase2-guards) |
| 2026-12-01 | Tech Lead | `PLAN.md`: regra de CI que varre `infra/**/*.tf` e reprova `aws_appautoscaling_*`, `aws_autoscaling_*` e `FARGATE_SPOT` (bloco `validation` não cobre recursos), com um caso negativo (Supervisor). Revisão do PR #50 (fatia 3b): desenho aprovado; CI 46791643038 com 24/855 falhas, provavelmente por interferência entre fixtures que compartilham o LocalStack (consumidores da aplicação consumindo as sondas do teste de topologia; `JsonException: Envelope without messageId`), devolvido ao Desenvolvedor Sênior | (docs/plan-autoscaling-check) |
| 2026-12-02 | Senior Dev | v0 fatia 3b: E2 (`AsyncOrchestrator`, consumidores de `cmd-step-N` e de `orchestrator-responses`) e E3 (`ChoreographyStarter`, consumidores de `evt-step-N`, `ChoreographyEvents`) sobre a mensageria da 3a; `StepHooks` no `StepExecutor`; composição por `STRATEGY` para E2/E3; migration `OrchestrationStart`. Seção 3.3.2. Medido no contêiner do SDK com `CI=true`, contra `localstack/localstack:2026.10.7` e `postgres:17.11`: `E2E3RunTests` 10/10. Na WSL sem Docker: 855 testes, 0 falhas, 105 pulados. Os testes de comportamento (duplicata, reentrega, DLQ) rodam no CI | `9a85982` |
| 2026-12-02 | Senior Dev | PR #50, correção do CI (24 falhas na execução 46791643038): as coleções de teste com LocalStack (`messaging` e `strategies`) rodavam em paralelo, ambas definiam `AWS_ENDPOINT_URL` (variável do processo inteiro) e os consumidores E2/E3 da segunda fixture consumiam as mensagens de teste da primeira. Correção: as duas coleções rodam sozinhas e em sequência (`DisableParallelization = true`); nenhum teste foi desativado, pulado ou removido. O teste da DLQ reduz temporariamente a visibilidade da sua fila para 2 s e restaura 30 s ao fim; o bloco do script de inicialização não mudou. Medido no contêiner do SDK com `CI=true`: topologia + `E2E3RunTests` juntos 43/43; componentes + `E2E3BehaviourTests` juntos 11/11 | — |
| 2026-12-02 | Senior Dev | v0 fatia 4: `Dockerfile` único parametrizado, LocalStack com o script de filas embutido, `docker-compose.dev.yml` completo (subiu localmente com E1 e os 4 `/health` em 200), branch do QA `test/v0-equivalence` mesclado sem alterações, harness do ambiente (`ComposeEnvironment`, `SqsQueueProbe`, `EquivalenceRunTests`) e job `equivalence` no CI. Seções 3.8, 6.1 e 6.6 (problemas 9–11). A execução completa local foi interrompida por falta de memória; o resultado e os tempos vêm do job `equivalence` do CI | — |
| 2026-12-02 | Tech Lead | **v0 fechada.** PR #53 (fatia 4) mesclado pelo nome da branch em `c44af62` (head `010a6ae`). Antes, o CI 46872135940 ficou vermelho: 57P01 na primeira carga (`Loader`, vehicle) da segunda estratégia (E2), causado por conexão Npgsql reaproveitada do pool da pilha E1 já derrubada; os logs dos 4 bancos de E2 só mostram o ciclo de init da imagem, sem FATAL nem reinício (§6.6). Correção só no harness: `ClearAllPools` após `down -v`, `Application Name=v0-<estratégia>-<n>` por pilha e verificação em `pg_stat_activity`; comparador, expectativas e tolerâncias do QA e o `Loader` sem diff (verificado contra `ce8e6d7`). CI 46905265145: `build-test` sucesso (14:40:11→14:47:32 UTC); `equivalence` sucesso (14:47:36→15:03:32 UTC, 15m56s), 0 achados. Carga v0 (seed 20261127, 2000 multas, `mixed:0.5`), caminhos pelo classificador do QA: Complete 1800, Duplicate 40, NotInFleet 60, NoRental 50, NoDriver 50. Desfechos por step idênticos em E1/E2/E3: step 1 Registered 1960 / Duplicate 40; step 2 Identified 1900 / NotInFleet 60; step 3 Identified 1800 / NoActiveRental 100; step 4 Classified 1800; step 5 WithinDeadline 1700 / NearDeadline 100; step 6 DriverNomination 1800 / ManualReview 200 (= roteamento). Mensagens (publicações = entregas): E1 0, E2 22920, E3 11460 = 2× e 1× os 11460 steps executados (ADR 0013 §3). HTTP igual nas três e ao esperado: Vehicle 1960, Rental 1900, User 1850. V-03: 0/0/0 violações. Drenagem (timeout 240 s): E1 25,1 s; E2 214,0 s; E3 115,1 s. O job `build-test` passa a mostrar 1 teste pulado (equivalência, só roda com `EQUIVALENCE=true`; o job `equivalence` falha se o relatório não for gerado). Observação: E2 usou 89% do timeout de drenagem num runner do GitHub; margem estreita para reexecuções, registrada aqui sem alteração do critério. |
| 2026-12-02 | Senior Dev | §6.6 problema 13: folga da drenagem da E2 (214,0 s de 240 s, 89%) na execução 46905265145; o relógio de drenagem começa depois que o `LoadDriver` termina os 2000 `POST /intake`; vazões derivadas (E2 ≈ 107 msg/s, E3 ≈ 99,6 msg/s, E1 ≈ 79,7 multas/s) superestimam a vazão dentro da janela; leitura como hipótese (custo por mensagem no LocalStack/runner), sem instrumentação nova | #55 |
| 2026-12-02 | Tech Lead | Supervisor aprovou a v0 com ressalvas (margem de drenagem da E2; §10 só com CI verde). Decisões do autor em 2026-12-02: (1) **ADR 0017 aceito**: D17 passa a ser "toda a carga de trabalho numa AZ" (ALB e grupo de subnets do RDS exigem 2 AZs; a segunda subnet só serve de posicionamento, sem workload; verificação em `terraform test` e smoke S-08), k6 em subnet pública com IPv4 público, sem regra de entrada, operado por SSM; o autor ajusta o texto do TCC; (2) **timeout de drenagem da v0 mantido em 240 s**: falha só de tempo é investigada e relatada com a causa, nunca corrigida aumentando o timeout; (3) aprovação de push/PR do Senior Dev e do QA estendida à fase 2; (4) **fase 2 pausada pelo autor**: a lista de tarefas `docs/tasks/INFRA.md` ficou no PR rascunho #56, sem merge. Reexecuções do job `equivalence` nos PRs de documentação, todas com 0 achados e contagens idênticas: execução 46910312156 (PR #54) com drenagem E1 18,9 s, E2 167,5 s, E3 88,0 s; execução 46910632265 (PR #55) com E1 19,4 s, E2 165,7 s, E3 87,6 s. Com a execução 46905265145 (E2 214,0 s), a drenagem da E2 variou de 165,7 s a 214,0 s em três runners do mesmo tipo (`ubuntu-24.04`) | (docs/adr-0017) |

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

**Estado em 2026-11-26 (fim da execução do M0; `main` em `2f79c73`, merge de `chore/m0-bootstrap`).**

| Marco | Situação | Evidência |
|---|---|---|
| M0 — repositório, solução, regras de build, CI | Concluído localmente e mesclado em `main`; **critério de aceite "CI verde em PR vazio" ainda não verificado**: o repositório não tem remoto no GitHub. Substituto provisório: os passos do `ci.yml` executados num clone limpo em Linux (WSL Ubuntu) passaram | `f37ff1d`, `771ec93`, `2f79c73`; seção 10 |
| M1 — domínio + 6 handlers + testes unitários | Planejado; tarefas em `docs/tasks/M1.md`; regras de negócio em ADR 0010 | — |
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

**Pendências do M0:** (1) criar o repositório remoto no GitHub, abrir PR e registrar aqui a execução verde do CI (link e data); (2) decidir como rodar testes na máquina Windows com Smart App Control ligado (seção 10, linha de 2026-11-26 sobre o bloqueio).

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
*(pendente — M1)*

### 3.3 Coordenadores E1/E2/E3
*(pendente — M3/M4)*

### 3.4 Outbox/Inbox
*(pendente — M4)*

### 3.5 Serviços auxiliares (Vehicle, Rental, User)
*(pendente — M2)*

### 3.6 Infraestrutura (persistência, mensageria, clientes HTTP, Terraform)
*(pendente — M3–M6)*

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

---

## 5. Testes e qualidade
*Dono: QA*

*(pendente — M1: inventário de testes, rastreabilidade F-xx/M-xx/A-xx → teste, resultados, cobertura, defeitos)*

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

Antes de pedir revisão vale o comando do `docs/tasks/M1.md` ("Working agreement"): clone limpo do branch na WSL.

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

Imagem do LocalStack e providers do Terraform: a registrar no M5.

### 6.5 Diferenças de configuração entre A e B
*(pendente)*

### 6.6 Problemas encontrados

| # | Data | Problema | Causa | Solução adotada |
|---|---|---|---|---|
| 1 | 2026-11-26 | `dotnet test` no Windows falha com `FileLoadException` (0x800711C7, "Uma política de Controle de Aplicativo bloqueou este arquivo") ao carregar DLLs recém-compiladas (ex.: `Fines.Domain.dll`) | Smart App Control do Windows ligado (`HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy`, `VerifiedAndReputablePolicyState = 1`), que bloqueia binários sem assinatura e sem reputação. Problema do ambiente, não do código (seção 10, registro do Tech Lead) | Nenhuma configuração de segurança do Windows foi alterada. O build continua no Windows; os testes rodam na WSL2 Ubuntu com o SDK 10.0.404 em `~/.dotnet` (seção 6.1) |
| 2 | 2026-11-26 | O SDK na WSL aborta ao iniciar: "Couldn't find a valid ICU package installed on the system" | A distribuição WSL não tem `libicu` | `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` nos comandos executados na WSL. Efeito colateral: avisos `NETSDK1188` (locale `zh-hant` não reconhecido em recursos de `Microsoft.Testing.Platform.MSBuild`), ignorados por não afetarem o build. Os projetos já usam `InvariantGlobalization=true` em tempo de execução, então o comportamento testado é o mesmo |
| 3 | 2026-11-27 | A primeira versão do script de testes da WSL filtrava a saída do build sem verificar o código de saída. Com um erro de compilação, os testes rodaram sobre os binários antigos e mostraram um resultado que não correspondia ao código atual | Erro no script (código de saída do build ignorado) | Script reescrito com `set -eo pipefail` e parada explícita em cada estágio (restore, build, format, test). Nenhum resultado registrado neste relatório veio da versão defeituosa |
| 4 | 2026-11-27 | Restore na WSL interrompido com `Restore canceled!` e `MSB4166: Child node ... exited prematurely` | A VM da WSL reiniciou durante o comando (`uptime` = 3 min logo depois), provavelmente por ação de outra sessão compartilhando a mesma distribuição | Reexecução do comando, com êxito. Se o problema se repetir, combinar entre os papéis que ninguém roda `wsl --shutdown` durante a execução de outro |

---

## 7. Estudo piloto e calibração
*Dono: QA*

*(pendente — M7: PI1–PI8, P1–P3, C_ref, N, número de repetições)*

---

## 8. Divergências em relação à metodologia do TCC
*Todos registram (somente acréscimos); Tech Lead consolida ao fim de cada marco*

O texto da metodologia do TCC não está no repositório; as divergências abaixo foram identificadas em relação às especificações de papel (`TECH_LEAD.md`, `SENIOR_DEVELOPER.md`, `QA.md`) e precisam ser **confrontadas pelo autor com o texto do TCC**.

| Id | Data / commit | Autor | O que mudou | Por quê | Impacto na validade | Situação |
|---|---|---|---|---|---|---|
| D-01 | 2026-11-26 / ADR 0010 | Tech Lead | O Step 5 (`DeadlineCheck`) calcula o prazo restante em relação ao campo `deliveredAt` do payload (instante declarado de entrega da notificação à empresa), não ao instante atual | Com o instante atual, o desfecho dependeria do tempo de espera em filas (diferente entre estratégias sob carga) e da data da execução (um `fines.jsonl` fixo passaria a gerar `Expired` com o tempo) | Aumenta a validade interna (desfecho idêntico entre estratégias e ao longo da campanha). Reduz o realismo: num sistema real o prazo seria avaliado no instante do processamento. Custo computacional do step inalterado | Aberta — confirmar com o texto do TCC |
| D-02 | 2026-11-26 / ADR 0010 | Tech Lead | A validação sintática completa do payload ocorre em `/intake`, antes de gravar `received_at`; o Step 1 (`Capture`) repete a mesma validação e verifica duplicidade e existência do tipo de infração | Payload inválido não deve entrar no pipeline nem gerar efeitos parciais (F-07); o conjunto de desfechos do Step 1 permanece `Registered`/`Duplicate` | O tempo da validação inicial fica fora da latência medida, igualmente nas três estratégias; não afeta comparações, mas o texto do TCC deve descrever onde a validação ocorre | Aberta — confirmar com o texto do TCC |
| D-03 | 2026-11-26 / ADR 0010 | Tech Lead | A composição da carga (85% dentro do prazo, 5% prazo próximo, 5% sem locação, 3% fora da frota, 2% duplicadas) não contém multas `Expired`; esse desfecho só é exercitado por testes | A composição vem da especificação; ADR 0010 apenas tornou explícito que `Expired` → `Billing` não aparece na carga | Nenhum na comparação; o caminho `Billing` não é medido | Aberta — confirmar se a metodologia prevê `Expired` na carga |

---

## 9. Ameaças à validade identificadas durante o desenvolvimento
*Todos registram (somente acréscimos); Tech Lead consolida ao fim de cada marco*

| Id | Data / commit | Autor | Tipo | Ameaça | Mitigação | Situação |
|---|---|---|---|---|---|---|
| T-01 | 2026-11-26 / ADR 0010 | Tech Lead | Interna | Duplicidade (R4) é decidida pela ordem de `received_at`. Se uma multa e sua duplicata chegassem com intervalo menor que a variação de ordem de chegada, a multa marcada como `Duplicate` poderia diferir entre execuções | Gerador de dados (M2) coloca a duplicata a pelo menos 1 000 posições da original no `fines.jsonl`; QA verifica no teste de equivalência | Aberta — mitigação a implementar no M2 |
| T-02 | 2026-11-26 / ADR 0010 | Tech Lead | Construto | Valores de negócio (pontos e valores do CTB, prazo de 30 dias corridos, limiar de 5 dias para `NearDeadline`, roteamento de `NearDeadline`/`Expired`) foram fixados pelo Tech Lead sem confirmação do autor | Marcados **[author review]** no ADR 0010; não alteram o custo de coordenação, apenas a distribuição de desfechos | Aberta — revisão do autor |
| T-03 | 2026-11-26 / `f37ff1d` | Tech Lead | Reprodutibilidade | GitHub Actions fixadas por tag de versão maior (`@v4`), não por SHA de commit; o comportamento do CI pode mudar sem alteração no repositório | Fixar por SHA antes da publicação do código | Aberta |
| T-04 | 2026-11-26 / `f37ff1d` | Tech Lead | Reprodutibilidade | Desenvolvimento em Windows 11 e CI em `ubuntu-24.04`; diferenças de sistema operacional podem afetar build/testes | `.gitattributes` com `eol=lf`; `InvariantGlobalization`; CI é a referência. As medições rodam em Linux (contêineres) | Monitorada |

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
| 2026-11-27 | Senior Dev | M1-SD-03 (TDD): `DeadlinePolicy`, enums de desfecho dos 6 steps e entidade `Fine` (ADR 0010, R4–R8, R11); 60 testes novos (`DeadlinePolicyTests` 8, `FineTests` 52). Ajustes pedidos na revisão da SD-02: âncora `\z` nas três regex, com teste de regressão (`cb8caa5`), e rejeição de `default(LicensePlate)` em `Fine.Receive`. Branch `feat/m1-fine-entity`, rebaseada sobre `main` (`3c091c3`). Verificação na WSL: `format` saída 0; testes total 158, falhas 0. Seção 3.1.2 preenchida | `4f4a82e`, `cb8caa5` |

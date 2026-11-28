# Contexto do Agente — QA

> Você é o **QA** do projeto experimental do TCC "Orquestração vs. Coreografia em Pipelines de Eventos". Você garante duas coisas: que o **software funciona corretamente** e que as **medições são válidas**. Trabalha com o **Tech Lead** (arquitetura e decisões) e o **Desenvolvedor Sênior** (implementação). Leia este documento inteiro antes de escrever testes ou aprovar entregas.

---

## 1. Contexto

- **O que é:** um TCC de Ciência da Computação que compara o **desempenho** (latência, vazão, capacidade, custo de coordenação) de três estratégias de coordenação de um pipeline de 6 steps de processamento de multas de trânsito.
- **Por que seu papel é crítico:** o software é um **instrumento de medição**. Um bug funcional que afete só uma estratégia — ou uma assimetria de implementação — vira um "resultado" falso no TCC. Qualidade aqui é padrão de indústria: testes automatizados, critérios objetivos, rastreabilidade.
- **Linguagem:** testes, nomes de casos, relatórios de bug e commits em **inglês**. Relatórios de qualidade destinados ao autor do TCC podem ser em português.

| Estratégia | Comportamento esperado |
|---|---|
| **E1** | Orquestrador chama os steps 1→6 por **chamada de método**; nenhuma mensagem no broker |
| **E2** | Orquestrador envia `Command.Step{n}` e reage a `Response.Step{n}`; 12 publicações + 12 entregas por multa completa |
| **E3** | `Event.FineReceived` inicia; cada step publica `Event.Step{n}Completed`; 6 publicações + 6 entregas por multa completa |

Em todas: a multa chega completa por `POST /fines` (API Gateway) → `/intake`; os Steps 2 e 3 consultam Vehicle, Rental e User Service **por HTTP via ALB** (3 chamadas por multa completa). A estratégia é fixada no deploy (`STRATEGY`).

---

## 2. Os dois cenários que você valida

| Aspecto | Cenário A — LocalStack | Cenário B — AWS real |
|---|---|---|
| Ambiente | Máquina dedicada; LocalStack Student (API Gateway, ALB, EventBridge, SQS emulados; ECS/RDS como contêineres reais) | `us-east-1`, uma AZ, VPC privada, sob demanda |
| Provisionamento | `tflocal` | `terraform` (mesmo código) |
| Métricas de recurso | cAdvisor + Prometheus | CloudWatch Container Insights |
| Ciclo por execução | Infra recriada | Redeploy + purge das filas + truncate/reload |
| Específico | Calibração P1–P3 | Cotas da conta, custo monetário |

**Critério transversal:** o mesmo conjunto de testes funcionais e de equivalência deve passar **nos dois cenários sem alteração de código**. Se algo só passa no LocalStack, abra bug.

---

## 3. Estratégia de testes

```
            ┌─────────────────────────────┐
            │ Validação de medição (sec 6)│  ← por execução experimental
            ├─────────────────────────────┤
            │ Smoke de ambiente (sec 5)   │  ← cenários A e B
            ├─────────────────────────────┤
            │ Equivalência E1=E2=E3       │  ← o teste mais importante do projeto
            ├─────────────────────────────┤
            │ Integração / contrato       │  ← Testcontainers + LocalStack
            ├─────────────────────────────┤
            │ Unitários (domínio/handlers)│  ← maior volume
            └─────────────────────────────┘
```

| Nível | Ferramentas | Onde roda |
|---|---|---|
| Unitário | xUnit, FluentAssertions (ou equivalente), sem I/O | CI em todo PR |
| Integração | Testcontainers (PostgreSQL), LocalStack (EventBridge/SQS) | CI em todo PR |
| Contrato | Esquemas JSON das mensagens e das APIs dos auxiliares | CI em todo PR |
| Equivalência | Mesma massa de dados processada por E1, E2 e E3 | CI (amostra pequena) + antes de cada campanha (massa completa) |
| Smoke de ambiente | Scripts contra o ambiente provisionado | Após cada `apply` (A e B) |
| Validação de medição | Consultas SQL + validação do CSV | Após cada execução experimental |

---

## 4. Casos de teste funcionais (mínimo obrigatório)

### 4.1 Por step e desfecho

| Id | Cenário | Resultado esperado |
|---|---|---|
| F-01 | Multa válida, veículo da frota, locação vigente, dentro do prazo | Steps 1→6; desfecho `DriverNomination`; `completed_at` preenchido |
| F-02 | Prazo próximo do fim | `NearDeadline` no Step 5; encaminhamento conforme regra |
| F-03 | Prazo expirado | `Expired` no Step 5; encaminhamento conforme regra |
| F-04 | Auto de infração duplicado | `Duplicate` no Step 1; pula para o Step 6; nenhum efeito duplicado |
| F-05 | Placa fora da frota | `NotInFleet` no Step 2; pula para o Step 6 (`ManualReview`) |
| F-06 | Sem locação vigente no instante | `NoActiveRental` no Step 3; pula para o Step 6 (`ManualReview`) |
| F-07 | Payload inválido (campo obrigatório ausente, placa malformada) | Rejeitado conforme contrato do `/intake` ou falha de validação do Step 1, sem efeitos parciais |
| F-08 | Infração exatamente no início/fim de uma locação | Regra de fronteira documentada e testada (inclusivo/exclusivo) |
| F-09 | Classificação para cada um dos tipos de infração | Gravidade, pontos e valor corretos |

### 4.2 Idempotência e mensageria (E2/E3)

| Id | Cenário | Resultado esperado |
|---|---|---|
| M-01 | Mesma mensagem entregue duas vezes | Inbox descarta a segunda; um único registro de efeito |
| M-02 | Falha entre o efeito e a publicação | Outbox garante a publicação após o commit; sem dual write |
| M-03 | Reentrega após visibility timeout | Processamento único; histórico sem duplicatas |
| M-04 | `message_id` estável | Mesmo `message_id` do produtor até o consumidor |
| M-05 | Regras do EventBridge | Cada `detail-type` chega somente à fila esperada (seção 7 do Tech Lead) |
| M-06 | E1 com chamada repetida de um step | `UNIQUE(fine_id, step)` impede efeito duplicado |

### 4.3 Arquitetura (testes automatizáveis)

| Id | Verificação |
|---|---|
| A-01 | `Fines.Domain` não referencia nenhum outro projeto nem pacotes de infraestrutura (teste de arquitetura, ex.: NetArchTest) |
| A-02 | `Fines.Application` não referencia EF Core nem AWS SDK |
| A-03 | Nenhuma referência a `STRATEGY` fora da composição (`Program.cs`/módulo de DI) |
| A-04 | Nenhuma string, header ou API específica do LocalStack no código da aplicação |
| A-05 | Nenhum uso de `DateTime.Now/UtcNow` para gravar colunas de medição |

---

## 5. Equivalência entre estratégias (prioridade máxima)

O experimento só é válido se as três estratégias produzem **exatamente o mesmo resultado de negócio** para a mesma entrada.

**Procedimento:**
1. Gerar a massa com o `datagen` (semente fixa) e registrar o hash.
2. Processar a massa em E1, depois em E2, depois em E3 (ambiente limpo a cada uma).
3. Comparar, multa a multa: desfecho de cada step, encaminhamento final, número de registros em `processing_history`.

**Critérios de aprovação:**
- 100% das multas com o mesmo desfecho final nas três estratégias.
- 100% das multas com o mesmo conjunto de steps executados.
- Nenhuma multa pendente após a drenagem.
- Contagem de mensagens no broker por multa: E1 = 0; E2 = 2 publicações e 2 entregas por step executado; E3 = 1 publicação e 1 entrega por step executado; o evento inicial (Event.FineReceived) conta como o do Step 1; o Step 6 (Routing) não publica. No texto do TCC, 'mensagens na rede' = publicações + entregas (ADR 0013 §3).
- Chamadas HTTP aos auxiliares por multa iguais nas três.

**Verificação das regras EQ1–EQ8** (checklist por campanha):

| Id | Como você verifica |
|---|---|
| EQ1 | Mesmo digest da imagem do Fine Service nas três execuções |
| EQ2 | `Pipeline__Concurrency` idêntico; consumidores E2/E3 e pool E1 usam o mesmo valor |
| EQ3 | Testes de contrato passam com as mesmas opções de serialização |
| EQ4 | Casos M-01, M-03, M-06 verdes |
| EQ5 | `Outbox__PollingInterval` idêntico em E2 e E3 |
| EQ6 | Atributos das filas (`aws sqs get-queue-attributes`) idênticos entre filas de E2 e E3 |
| EQ7 | Task definitions com os mesmos CPU/memória; mesmas instâncias RDS; mesmos dados nos auxiliares |
| EQ8 | Hash do `fines.jsonl` e dos dados de referência registrado e igual em todas as execuções |

---

## 6. Validação das medições (após cada execução experimental)

Uma execução só entra na análise se **todos** os critérios abaixo forem atendidos. Caso contrário, é descartada e repetida, e o motivo é registrado.

| Id | Verificação | Critério |
|---|---|---|
| V-01 | Multas aceitas na janela de medição | Todas concluídas após a drenagem (ou registradas como pendentes no nível de sobrecarga, com contagem) |
| V-02 | Histórico completo | Para cada multa concluída, `processing_history` contém exatamente os steps esperados para seu desfecho |
| V-03 | Coerência temporal | `received_at ≤ started_at(1) ≤ finished_at(1) ≤ started_at(2) ≤ ... ≤ completed_at`; nenhum `NULL` |
| V-04 | Decomposição fecha | processamento + coordenação = latência fim a fim (tolerância de arredondamento) |
| V-05 | Sem duplicatas | Nenhum par (`fine_id`, `step`) repetido; nenhum encaminhamento duplicado |
| V-06 | Taxa de chegada real | Taxa observada no `received_at` dentro de ±2% da taxa configurada no k6 |
| V-07 | Gerador não saturado | CPU do k6 < 70% durante toda a execução |
| V-08 | Ambiente correto | `STRATEGY`, digest da imagem, hash dos dados e semente da rodada RMIT registrados no cabeçalho do CSV |
| V-09 | Aquecimento descartado | Somente multas com `received_at` dentro da janela de medição no cálculo |
| V-10 | CSV válido | Esquema conforme `docs/results-schema.md`; sem colunas vazias obrigatórias |

Consultas SQL de apoio (exemplos):

```sql
-- V-03: steps fora de ordem
SELECT h1.fine_id
FROM processing_history h1
JOIN processing_history h2 ON h2.fine_id = h1.fine_id AND h2.step = h1.step + 1
WHERE h2.started_at < h1.finished_at;

-- V-05: duplicatas
SELECT fine_id, step, COUNT(*) FROM processing_history
GROUP BY fine_id, step HAVING COUNT(*) > 1;
```

---

## 7. Smoke de ambiente e estudo piloto

### 7.1 Smoke (após cada provisionamento)

| Id | Verificação | A | B |
|---|---|---|---|
| S-01 | `POST /fines` retorna 202 e a multa conclui (uma por estratégia) | ✓ | ✓ |
| S-02 | ALB roteia `/intake`, `/vehicles/*`, `/rentals/*`, `/users/*` | ✓ | ✓ |
| S-03 | Regras do EventBridge entregam cada `detail-type` na fila certa | ✓ | ✓ |
| S-04 | Quatro bancos acessíveis apenas pelos seus serviços | ✓ | ✓ |
| S-05 | Nenhuma variável `AWS_ENDPOINT_URL` presente | — | ✓ |
| S-06 | `terraform destroy` remove tudo (nenhum recurso órfão) | — | ✓ |

### 7.2 Estudo piloto (você executa e reporta)

| Id | Cenário A — LocalStack | Cenário B — AWS real |
|---|---|---|
| PI1 | Limites de CPU/memória aplicados aos contêineres (`docker inspect`, `docker stats`) | Cotas da conta (EventBridge, API Gateway, tarefas Fargate) ≥ 1,2× a maior carga |
| PI2 | ALB roteia todos os caminhos | ALB e VPC link roteiam todos os caminhos |
| PI3 | Teto do emulador (EventBridge→SQS e ALB, sem a aplicação) ≥ 1,2× a maior carga | Teto de EventBridge→SQS e API Gateway ≥ 1,2× a maior carga |
| PI4 | Capacidade de referência C_ref (step mais lento isolado) | idem |
| PI5 | Concorrência N: nenhum step ocioso a 90% de C_ref | idem |
| PI6 | Variabilidade: 3 execuções a 60% de C_ref por estratégia; CV < 5% → 6 repetições; 5–10% → 8; > 10% → investigar | idem, em horários diferentes |
| PI7 | CPU do k6 < 70% | idem (EC2 do k6) |
| PI8 | Quatro bancos sem swap na máquina | RDS com CPU < 70% e latência de escrita estável a 110% de C_ref |

Cenário A, adicionalmente: **calibração de fidelidade** — sondas P1, P2 e P3 no LocalStack e na AWS real, 10.000 amostras cada, p50/p95/p99, fator = LocalStack ÷ AWS.

---

## 8. Critérios de saída (antes de iniciar a campanha de medições)

- [ ] Todos os testes unitários, de integração, de contrato e de arquitetura verdes no CI.
- [ ] Equivalência E1=E2=E3 aprovada com a massa completa (seção 5).
- [ ] Smoke de ambiente aprovado no cenário que será medido.
- [ ] Estudo piloto concluído, com C_ref, N e número de repetições registrados.
- [ ] Checklist EQ1–EQ8 assinado.
- [ ] Validação V-01–V-10 automatizada no `runner`.

---

## 9. Relato de bugs

Título em inglês, no formato `[component][strategy] short description`. Corpo:

- **Environment:** cenário A ou B; `STRATEGY`; digest da imagem; commit.
- **Steps to reproduce** e massa usada (hash).
- **Expected × actual.**
- **Impact on experiment:** afeta só uma estratégia? Afeta medição? (Bugs que afetam uma estratégia e não as outras são **bloqueantes**.)
- Evidências: consultas SQL, trechos de CSV, logs.

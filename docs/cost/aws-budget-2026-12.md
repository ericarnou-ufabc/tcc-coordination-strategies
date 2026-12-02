# Orçamento AWS: host do cenário A (opção B) + cenário B + sondas P1–P3

Autor: Tech Lead. Data: 2026-12-01. Pedido do autor (via Supervisor). Limite: **US$ 100** de crédito numa conta AWS nova.

**Regra deste documento:** todo **preço** tem fonte oficial da AWS, com data de publicação. **Horas, volumes de carga e tamanhos de disco são premissas de planejamento**, marcadas com (P). Os preços não dependem delas; o total depende, e por isso aparece como fórmula sempre que a premissa é incerta.

## 1. Preços (us-east-1, sob demanda, Linux)

| Item | Preço | Fonte (publicação) |
|---|---|---|
| EC2 m7g.8xlarge (32 vCPU, 128 GiB, Graviton3) | US$ 1,3056/h | dados da página de preços do EC2, `b0.p.awsstatic.com/pricing/2.0/meteredUnitMaps/ec2/USD/current/ec2-ondemand-without-sec-sel/US East (N. Virginia)/Linux/index.json` (2026-12-01T19:55:09Z) |
| EC2 c7g.8xlarge (32 vCPU, 64 GiB) | US$ 1,1600/h | idem |
| EC2 m7g.4xlarge (16 vCPU, 64 GiB) | US$ 0,6528/h | idem |
| EC2 m7g.large (2 vCPU, 8 GiB) | US$ 0,0816/h | idem |
| EC2 m7i.8xlarge (32 vCPU, 128 GiB, x86) | US$ 1,6128/h | idem |
| EC2 c7g.xlarge (k6 do cenário B) | US$ 0,1450/h | idem |
| EBS gp3 | US$ 0,08/GB-mês (3 000 IOPS e 125 MB/s incluídos) | Price List API, AmazonEC2 us-east-1 `index.csv`, vigência 2026-11-01 |
| Snapshot EBS (Standard) | US$ 0,05/GB-mês | idem |
| RDS PostgreSQL db.m7g.large Single-AZ | US$ 0,168/h | Price List API, AmazonRDS us-east-1 (2026-12-01T21:00:18Z) |
| RDS gp3 (PostgreSQL, Single-AZ) | US$ 0,115/GB-mês | idem |
| Fargate x86 | US$ 0,04048/vCPU-h; US$ 0,004445/GB-h | Price List API, AmazonECS (2026-11-25T15:02:50Z) |
| Fargate ARM | US$ 0,03238/vCPU-h (preço de memória ARM não encontrado; uso o x86, conservador) | idem |
| ALB | US$ 0,0225/h + US$ 0,008/LCU-h | Price List API, AWSELB (2026-11-25T18:58:32Z) |
| API Gateway HTTP API | US$ 1,00/milhão de requisições | Price List API, AmazonApiGateway (2026-11-23T17:45:59Z) |
| EventBridge (eventos customizados) | US$ 1,00/milhão | Price List API, AWSEvents (2026-11-25T15:01:23Z) |
| SQS Standard | US$ 0,40/milhão de requisições | Price List API, AWSQueueService (2026-11-25T15:01:23Z) |
| VPC interface endpoint | US$ 0,01/h por endpoint por AZ | Price List API, AmazonVPC (2026-11-30T18:27:28Z) |
| CloudWatch: métricas customizadas / ingestão de logs | US$ 0,30/métrica-mês (primeiras 10 000); US$ 0,50/GB | Price List API, AmazonCloudWatch (2026-11-25T15:02:40Z) |

Price List API: `https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/<serviço>/current/us-east-1/index.json`. A página `aws.amazon.com/ebs/pricing/` carrega a tabela dinamicamente e não mostra o preço de us-east-1 em texto; por isso o EBS veio do CSV da Price List.

## 2. Host do cenário A

**Dimensionamento.** O cenário A precisa dos mesmos limites de CPU e memória do cenário B (EQ7, TECH_LEAD §4), mais o que só existe em A:

| Componente | vCPU | GiB | Origem do limite |
|---|---|---|---|
| Fine Service | 2 | 4 | igual ao B |
| 3 auxiliares | 1,5 | 3 | 3 × 0,5/1, igual ao B |
| 4 PostgreSQL | 8 | 32 | 4 × db.m7g.large (2/8), igual ao B |
| k6 | 4 | 8 | igual ao EC2 c7g.xlarge do B |
| LocalStack (API Gateway, ALB, EventBridge, SQS, ECS) | 2 (P) | 4 (P) | sem equivalente no B; o PI3 confirma |
| cAdvisor + Prometheus | 1 (P) | 2 (P) | — |
| SO, Docker, emulação do ECS | 2 (P) | 4 (P) | — |
| **Total** | **≈ 20,5** | **≈ 57** | |

**Escolha: m7g.8xlarge (32 vCPU, 128 GiB, Graviton3).**
- Sobram ~11 vCPU (≈ 35%), o que dá folga para o PI7 (CPU do k6 abaixo de 70%) e para ruído do SO. A memória sobra para o PI8 (bancos sem swap).
- Em Graviton, cada vCPU é um núcleo físico, sem SMT. Isso é o mais perto de "núcleos não compartilhados" sem pagar Dedicated Instance.
- É a mesma família (Graviton3) do RDS m7g e do k6 c7g do cenário B, o que ajuda a calibração P1–P3 (fator LocalStack ÷ AWS).
- O LocalStack 2026.10.7 publica imagem arm64. As imagens do projeto precisam ser publicadas para arm64; o .NET 10 suporta isso.
- Não é burstable (família m7g) e roda sob demanda, sem Spot.

**Alternativas.** m7i.8xlarge (x86, US$ 1,6128/h) custa 24% mais sem ganho para o experimento. c7g.8xlarge (64 GiB) ficaria com ~7 GiB de folga sobre os ~57 estimados, apertado para o PI8; vira corte só se o piloto medir menos memória (corte C1).

**Horas (P)**

| Fase | Horas | Premissa |
|---|---|---|
| Setup (Docker, imagens, `tflocal`, smoke) | 6 | — |
| Piloto A: PI1–PI8 + P1–P3 no LocalStack | 8 | PI4 (busca do C_ref) e PI6 (3 execuções × 3 estratégias) dominam |
| Campanha D19 | 12 | D19 |
| Margem para repetições descartadas (V-01..V-10) | 6 | ≈ 30% de piloto + campanha |
| Ociosidade entre comandos nas sessões | 4 | — |
| **Total** | **36** | instância parada fora das sessões |

**Custo do host A**
- EC2: 36 h × US$ 1,3056 = **US$ 47,00**.
- EBS gp3 de 200 GB (P: imagens, 4 bancos, TSDB do Prometheus, resultados) mantido por meio mês (P: janela do piloto e da campanha): 200 × 0,08 × 0,5 = **US$ 8,00**.
- Snapshot do volume: sem custo se o volume for mantido; com snapshot entre janelas, ver corte C3.
- **Subtotal A ≈ US$ 55,00.**

## 3. Cenário B (plano reduzido, D17), recalculado

**Custo fixo por hora com a infraestrutura de pé**

| Item | Conta | US$/h |
|---|---|---|
| RDS ×4 db.m7g.large | 4 × 0,168 | 0,6720 |
| Fargate x86: Fine (2 vCPU/4 GB) + 3 auxiliares (0,5/1) | 2×0,04048 + 4×0,004445 + 3×(0,5×0,04048 + 1×0,004445) | 0,1728 |
| ALB (P: 2 LCU sob carga) | 0,0225 + 2×0,008 | 0,0385 |
| VPC endpoints (P: 6: EventBridge, SQS, ECR api, ECR dkr, Logs, SSM/Secrets), 1 AZ | 6 × 0,01 | 0,0600 |
| EC2 c7g.xlarge (k6) | — | 0,1450 |
| **Total** | | **≈ 1,088/h** |

**Horas do B (P):** setup e smoke 3, piloto B (PI1–PI8 e P1–P3) 8, campanha 12, margem 6, ociosidade 1 = **30 h**. A infraestrutura é criada por campanha e destruída ao fim (TECH_LEAD §4).

- Fixo: 30 × 1,088 = **US$ 32,65**.
- RDS gp3 (P: 4 × 20 GB) pelas 30 h: 80 × 0,115 × 30/730 = **US$ 0,38**.
- Container Insights (P: ~50 métricas, padrão, não enhanced) pelas 30 h: 50 × 0,30 × 30/730 = **US$ 0,62**, mais logs de desempenho (P: < 1 GB) < **US$ 0,50**.

**Custo variável (mensagens), depende do C_ref (desconhecido até o PI4)**

- Multas da campanha D19 em função de C_ref = R multas/s: medição de 1 + 5 min × 4 níveis (média 72,5% de R) × 6 repetições × 3 estratégias = 25 920 s, mais a rampa de 12 min × 5 × 3 a 70% de R em média = 7 560 s. Total **≈ 24 084 × R multas**.
- Custo por multa:
  - API Gateway: 1 requisição.
  - E2: 12 eventos EventBridge, 12 SendMessage do SQS (alvo da regra) e ~2,4 requisições de receive/delete em lote → ≈ US$ 1,8×10⁻⁵.
  - E3: metade disso, ≈ US$ 0,9×10⁻⁵.
  - E1: 0.
  - Média com 1/3 da carga por estratégia: ≈ **US$ 1,0×10⁻⁵ por multa**.
- **Variável ≈ US$ 0,24 × R.** Para R = 50 multas/s: US$ 12; R = 100: US$ 24; R = 200: US$ 48. O piloto B acrescenta cerca de 20% disso.

## 4. Sondas P1–P3 na AWS real
10 000 amostras × 3 sondas, a taxa baixa, rodam dentro das horas do piloto B (já contadas). Requisições: ~30 000 eventos e mensagens ≈ **US$ 0,05**.

## 5. Total e comparação com US$ 100

| | R = 50/s | R = 100/s | R = 200/s |
|---|---|---|---|
| Host A | 55,00 | 55,00 | 55,00 |
| B fixo | 34,15 | 34,15 | 34,15 |
| B variável (campanha + 20% do piloto) | 14,40 | 28,80 | 57,60 |
| Sondas | 0,05 | 0,05 | 0,05 |
| **Total** | **≈ 103,60** | **≈ 118,00** | **≈ 146,80** |

**Não cabe em US$ 100 em nenhum dos três C_ref.** O excesso cresce com o C_ref, que só o PI4 vai medir.

## 6. Cortes possíveis sem mudar o D19

| Id | Corte | Economia | Efeito na validade |
|---|---|---|---|
| C1 | Host A em c7g.8xlarge (64 GiB) em vez de m7g.8xlarge, **só se** o PI8 medir uso de memória ≤ 50 GiB | (1,3056 − 1,16) × 36 ≈ US$ 5,24 | Nenhum se o PI8 passar; a folga de memória diminui |
| C2 | Setup do host A (6 h) numa instância pequena não usada para medir (m7g.large, US$ 0,0816/h), com o mesmo volume EBS remontado na m7g.8xlarge para piloto e campanha | 6 × (1,3056 − 0,0816) ≈ US$ 7,34 | Nenhum: o setup não é medido |
| C3 | EBS de 120 GB em vez de 200, e snapshot + exclusão do volume se a janela passar de 1 semana | ≈ US$ 3–6 | Nenhum; restaurar o snapshot custa tempo |
| C4 | Rodar a campanha A sem supervisão (o runner encadeia as execuções), reduzindo a ociosidade de 4 h para 1 h no A e de 1 h para 0 no B | ≈ 3 × 1,3056 + 1 × 1,088 ≈ US$ 5 | Nenhum |
| C5 | Margem de descarte de 30% para 15% (6 → 3 h no A e no B) | ≈ 3 × 1,3056 + 3 × 1,088 ≈ US$ 7 | Nenhum direto; aumenta o risco de faltar orçamento se houver muitos descartes |
| C6 | Rodar o piloto e a campanha do B no mesmo dia que o PI4 do B, sem destruir a infraestrutura no meio, para economizar setup | ≈ US$ 3 | Nenhum |
| **Soma C1–C6** | | **≈ US$ 30** | |

Com C1–C6: **≈ US$ 74 (R = 50), US$ 88 (R = 100), US$ 117 (R = 200)**. Cabe em US$ 100 só se o C_ref ficar abaixo de ~140 multas/s (59,2 fixo + 0,288 × R ≤ 100).

**Cortes que mudam uma decisão D#** (o Supervisor escala ao Eric; não aplico):
- RDS db.m7g.large → classe menor: o D17 fixa a m7g.large; classes burstable são proibidas.
- Menos níveis, repetições ou duração: mudam o D19.
- Cenário B condicionado a sobrar crédito depois do A: muda o escopo da v2.

## 7. Restrições da conta nova (precisam de verificação pelo Eric)
Não tenho credenciais da conta, e o servidor MCP da AWS desta sessão falhou ao conectar. Nada abaixo foi verificado por mim; são os itens a conferir antes do setup.

1. **Plano da conta (Free plan ou Paid plan)** e regras do crédito de US$ 100: no console, Billing and Cost Management → Free Tier / Credits, verificar a validade do crédito, os serviços elegíveis (EC2, RDS, Fargate, EventBridge, SQS, API Gateway, ALB, VPC endpoints, CloudWatch) e se o plano gratuito restringe tipos de instância ou serviços. Se restringir m7g.8xlarge, Fargate ou RDS, é preciso mudar para o Paid plan, que mantém o crédito restante. Confirmar isso no console.
2. **Cotas (Service Quotas, us-east-1):**
   - EC2 "Running On-Demand Standard (A, C, D, H, I, M, R, T, Z) instances" (`L-1216C47A`): precisa de ≥ 36 vCPU (32 do host A + 4 do k6 do B, se coexistirem). Contas novas costumam ter cota baixa, então peça o aumento antes:
     `aws service-quotas get-service-quota --service-code ec2 --quota-code L-1216C47A --region us-east-1`
   - Fargate "Fargate On-Demand vCPU resource count" (`L-3032A538`): precisa de ≥ 4 vCPU (2 + 3 × 0,5):
     `aws service-quotas get-service-quota --service-code fargate --quota-code L-3032A538 --region us-east-1`
   - RDS "DB instances" (`L-7B6409FD`): ≥ 4.
3. **AWS Budget com alerta** (console: Billing → Budgets → Create budget → Cost budget → mensal, US$ 100; alertas em 50%, 80% e 100% do custo real e 100% do previsto, por e-mail). Pela CLI, com o arquivo `budget.json` (`{"BudgetName":"tcc-100","BudgetLimit":{"Amount":"100","Unit":"USD"},"TimeUnit":"MONTHLY","BudgetType":"COST"}`):
   `aws budgets create-budget --account-id <id> --budget file://budget.json --notifications-with-subscribers file://notifications.json`.
   Recomendo também uma **Budget action** ou um alarme que avise ao chegar em US$ 80, porque o orçamento só alerta, não para os recursos.

## 8. Host do cenário A fora da AWS (pedido do Supervisor, 2026-12-01) — **NÃO ADOTADO** (ADR 0016: cenário A adiado; nenhum host Azure será contratado)

Objetivo: pagar o host A com créditos do GitHub Student Developer Pack e deixar os US$ 100 da AWS inteiros para o B e as sondas. Pelo §5, isso cabe até com R = 200/s: 146,80 − 55,00 = 91,80.

### 8.1 Ofertas de nuvem do Student Pack hoje
Fonte: `https://education.github.com/pack` e `/pack/offers`, lidas em 2026-12-01. As páginas não mostram data nas ofertas de nuvem.

| Provedor | Texto da oferta | Serve para o host A? |
|---|---|---|
| Microsoft Azure (18+) | "Free access to 25+ Microsoft Azure cloud services plus $100 in Azure credit." | Sim, se a cota de vCPU permitir (§8.3) |
| Microsoft Visual Studio Dev Essentials | "1 free year of Azure services with $200 credit for the 1st month and more." | Talvez: o crédito vale por 1 mês |
| Heroku | "$13 USD per month for 24 months." | Não: PaaS, sem VM nem Docker privilegiado |
| LocalStack | "Free license to LocalStack's most powerful AWS emulator…" | É a licença do emulador (D16), não um host |
| Outras (MongoDB, Appwrite, Camber, Deepnote, Codespaces, Pages…) | — | Não: nenhuma dá uma VM de ~32 vCPU |

**A DigitalOcean não aparece mais no pack** (nenhuma oferta dela nas duas páginas). Não há crédito de estudante para ela.

Azure for Students (`https://azure.microsoft.com/en-us/free/students/`, lida em 2026-12-01): "$100 credit … within 12 months", "no credit card required". Quando o crédito acaba, "your subscription and products will be disabled" se o titular não migrar para pago. A página não declara limite de tamanho de VM nem cota de vCPU. A FAQ da Microsoft sobre Azure for Students em learn.microsoft.com respondeu 404.

### 8.2 Instâncias candidatas (≈ 32 vCPU; precisa de ≥ 20,5 vCPU e ≥ 57 GiB, §2)

| Provedor / tipo | vCPU / GiB | US$/h | Fonte (data) | Horas cobertas pelo crédito (de 36) |
|---|---|---|---|---|
| Azure D32s v5 | 32 / 128 | 1,536 | Azure Retail Prices API, eastus, Linux, Consumption (vigência 2021-11-01; consultada em 2026-12-01) | US$ 100: 65 h → **as 36 h** |
| Azure F32s v2 | 32 / 64 | 1,353 | idem (vigência 2025-10-01) | 73 h → **as 36 h** (64 GiB: folga apertada para o PI8, como a c7g.8xlarge) |
| Azure E32as v5 | 32 / 256 | 1,808 | idem (vigência 2021-12-01) | 55 h → as 36 h |
| DigitalOcean CPU-Optimized | 32 / 64 | 1,000 | `digitalocean.com/pricing/droplets` (lida em 2026-12-01) | **0 h**: não há crédito de estudante; seria pago pelo autor (36 × 1,00 = US$ 36) |
| DigitalOcean General Purpose | 32 / 128 | 1,500 | idem | 0 h (pago: US$ 54) |

Recomendação, se a cota permitir: **Azure D32s v5**. Ela tem a mesma folga de memória da m7g.8xlarge, e os US$ 100 cobrem as 36 h com ~US$ 45 sobrando para disco (Managed Disk, preço a cotar se essa opção avançar) e repetições.

### 8.3 Restrições a verificar (não verificadas por mim)
- **Cota de vCPU da assinatura Azure for Students:** nenhuma das páginas lidas a declara. Antes de qualquer setup, o autor deve abrir o portal do Azure → Subscriptions → Usage + quotas e conferir, na região escolhida, "Total Regional vCPUs" e a cota da família (Standard DSv5 ou FSv2) para ≥ 32 vCPU. Se ela for menor e a assinatura de estudante não aceitar aumento, a opção Azure cai.
- **Visual Studio Dev Essentials:** o crédito de US$ 200 vale só no 1º mês. Piloto e campanha precisariam caber nessa janela. A exigência de cartão não foi verificada.
- **Crédito do Azure for Students no Marketplace:** não pode ser usado ("can't be used for Azure Marketplace offers"). Use imagem Linux padrão, não de terceiros.

### 8.4 Efeito na validade de um host x86 ou de outro provedor
- **Piloto e campanha do cenário A:** nada muda no desenho. O PI1 continua verificando se os limites de CPU e memória são aplicados aos contêineres, agora no host escolhido.
- **Calibração P1–P3 (fator LocalStack ÷ AWS):** concordo com a leitura do Supervisor. O fator compara o caminho emulado (LocalStack, no host A) com o caminho real (EventBridge/SQS/ALB na AWS), não processador com processador. "Mesma família Graviton" era uma conveniência, não um requisito. Ressalva: o fator vale para "LocalStack **neste** host". Um host mais rápido ou mais lento muda o numerador. Por isso o DEV_REPORT §6 e o texto do TCC devem registrar o tipo exato do host (provedor, SKU, vCPU, memória, CPU) junto com o fator. Nenhum fator é portátil entre hosts.
- **vCPU com SMT:** no Azure (Dsv5, Fsv2) e na DigitalOcean, 1 vCPU = 1 thread de hardware, enquanto no Graviton 1 vCPU = 1 núcleo. Com SMT, há mais chance de interferência entre threads irmãs, o que aumenta a variabilidade. Isso não enviesa uma estratégia em relação à outra, porque as três rodam no mesmo host e na mesma ordem sorteada (RMIT). O PI6 (CV entre repetições) é quem mostra se o ruído cabe no número de repetições.
- **Imagens:** em host x86, as imagens do projeto são publicadas para amd64. Imagem multi-arch serve para os dois.

## 9. Recálculo: só o cenário B com US$ 200 (ADR 0016, 2026-12-01)

O cenário A e as sondas P1–P3 estão adiados, então o crédito de **US$ 200** cobre só o cenário B. Os preços são os mesmos do §1.

**Horas do B (P):** 40 h. São as 30 h do §3 mais 10 h, porque sem o ensaio no cenário A a depuração e o smoke (S-01..S-06) acontecem direto na AWS.

| Item | Conta | US$ |
|---|---|---|
| Fixo | 40 h × 1,088 | 43,52 |
| RDS gp3 (P: 4 × 20 GB) | 80 × 0,115 × 40/730 | 0,50 |
| Container Insights (P: ~50 métricas) + logs (P: < 1 GB) | 50 × 0,30 × 40/730 + < 0,50 | ≈ 1,32 |
| **Subtotal fixo** | | **≈ 45,34** |
| Variável (campanha D19 + 20% de piloto) | 0,241 × R × 1,2 | ≈ 0,289 × R |

| C_ref R (multas/s) | Total do B | Sobra dos US$ 200 |
|---|---|---|
| 50 | ≈ 59,79 | ≈ 140 |
| 100 | ≈ 74,24 | ≈ 126 |
| 200 | ≈ 103,14 | ≈ 97 |

**Cabe nos US$ 200 até R ≈ 535 multas/s** ((200 − 45,34) ÷ 0,289). Nenhum corte do §6 é necessário. A sobra cobre repetições descartadas além da margem e, se o autor quiser, a volta do cenário A ou das sondas (ADR 0016: adiados, opcionais). Se o crédito vier com regras (validade, serviços elegíveis, plano gratuito), as verificações do §7 continuam valendo antes do primeiro `apply`.

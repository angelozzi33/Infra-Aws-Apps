# Especificação técnica das aplicações (Infra-Aws-Apps)

| Item | Valor |
|---|---|
| Sistema | Modelo `template-app`, aplicações `relatorio-despesas` e `site-interno`, workflows de CI e deploy |
| Data | 29/12/2026 |
| Versão | As aplicações não têm número de versão. Biblioteca `Marutech.InfraAws.Cdk` 0.1.7 |
| Commit de base | `47570e4` |
| Documento irmão | [Especificação funcional](ESPECIFICACAO_FUNCIONAL.md) |

Este documento descreve como as aplicações estão construídas, conforme o código. O que existe implantado na AWS não foi consultado. Este repositório é público: contas, chaves e configurações internas ficam fora dele.

## 1. Visão geral

```mermaid
flowchart LR
  P["Pessoa"] --> CF["CloudFront"]
  P -->|"login"| COG["Cognito da plataforma"]
  CF -->|"arquivos"| S3["S3 privado"]
  CF -->|"/api/*"| GW["API Gateway HTTP"]
  GW -->|"token conferido"| L["Lambda C#"]
  L --> D["DynamoDB"]
```

Cada aplicação é uma stack por ambiente, com o nome `infra-aws-<nome>-<ambiente>`. Tudo é *serverless*: não há servidor ligado, e o custo acompanha o uso.

> **Conceito: CDK e biblioteca.** O CDK permite escrever a infraestrutura em C#. Aqui a aplicação não descreve recurso por recurso: ela usa o padrão `AppWebDados`, da biblioteca da plataforma, que já traz login, site, API e banco dentro das regras.

## 2. Stack tecnológica

| Camada | Tecnologia | Versão | Onde está |
|---|---|---|---|
| Runtime | C#, .NET | `net10.0`, ARM64 | `*.csproj` |
| Infraestrutura | Marutech.InfraAws.Cdk | 0.1.7 | `Directory.Packages.props` |
| Infraestrutura | Amazon.CDK.Lib, Constructs, Cdklabs.CdkNag | 2.277.0, 10.8.1, 2.38.2 | `Directory.Packages.props` |
| Back-end | Amazon.Lambda.Core, APIGatewayEvents, Serialization.SystemTextJson | 3.4.0, 3.0.1, 3.0.1 | `Directory.Packages.props` |
| Banco | AWSSDK.DynamoDBv2 | 4.1.0.2 | `Directory.Packages.props` |
| Testes | xunit, runner, Microsoft.NET.Test.Sdk | 2.9.3, 3.1.5, 18.12.0 | `Directory.Packages.props` |
| Front-end | JavaScript puro, sem dependência nem build | não se aplica | `frontend/` |
| Pipeline | GitHub Actions, Node.js 22, CDK CLI 2.1148.1 | não se aplica | `.github/workflows/` |

O `nuget.config` busca os pacotes `Marutech.*` só no GitHub Packages e os demais no nuget.org. O GitHub Packages exige token de leitura até no computador do desenvolvedor.

## 3. Estrutura do repositório

| Caminho | Conteúdo |
|---|---|
| `template-app/` | Modelo copiado pelo Portal |
| `apps/relatorio-despesas/`, `apps/site-interno/` | Aplicações |
| `<app>/app.json` | Governança, gerada pelo Portal |
| `<app>/backend/src/App.Backend/Funcao.cs` | Rotas e acesso ao banco |
| `<app>/backend/src/App.Backend/Transformacao.cs` | Validação, leitura do CSV e relatório, sem AWS |
| `<app>/backend/tests/` | Testes xUnit |
| `<app>/frontend/` | `index.html`, `css/`, `img/` e `js/` (`api`, `app`, `auth`, `ui`) |
| `<app>/infra/` | `Program.cs` e `cdk.json` |
| `<app>/scripts/implantar-sandbox.ps1` | Implantação de teste |
| `<app>/.claude/` | Permissões, hook e skill do Claude Code |
| `.github/workflows/` | `ci.yml` e `deploy.yml` |

As duas aplicações são cópias do modelo. Diferem no `app.json` e, em `site-interno`, na página de demonstração `frontend/teste.html` com `frontend/css/teste.css`. Uma correção no modelo **não chega sozinha** às aplicações: precisa ser repetida em cada pasta.

## 4. Arquitetura de execução

> **Conceito: PKCE.** O navegador cria um segredo por login e envia só o hash. O código de retorno, sozinho, não serve para obter o token.

```mermaid
sequenceDiagram
  participant N as Navegador
  participant C as Cognito
  participant G as API Gateway
  participant L as Lambda
  participant D as DynamoDB
  N->>N: lê config.json
  N->>C: authorize com PKCE e lang=pt-BR
  C-->>N: retorna o code
  N->>C: troca por tokens
  N->>G: GET /api/registros com o token
  G->>G: confere emissor, validade e cliente
  G->>L: evento
  L->>D: Query do mês
  D-->>L: itens
  L-->>N: JSON
```

O navegador guarda a sessão em `sessionStorage`, nas chaves `app.sessao`, `app.pkce` e `app.motivo`. Não há processamento em segundo plano nem agenda.

## 5. Modelo de dados

Uma tabela por aplicação, sob demanda, com chave `pk` + `sk` e sem índice secundário.

| Atributo | Conteúdo |
|---|---|
| `pk` | `MES#AAAA-MM` |
| `sk` | `REG#<id>`, em que o id é a data mais 12 caracteres hexadecimais |
| `dados` | JSON do lançamento |

| Campo do JSON | Conteúdo |
|---|---|
| `id` | Identificador, começa pela data |
| `data` | `AAAA-MM-DD` |
| `categoria` | Até 60 caracteres, normalizada |
| `descricao` | Até 200 caracteres |
| `valor` | Decimal, acima de zero e até 1.000.000 |
| `criadoPor`, `criadoEm` | Autoria e horário |

```mermaid
erDiagram
  MES ||--o{ LANCAMENTO : contem
  MES {
    string chaveDoMes
  }
  LANCAMENTO {
    string id
    string data
    string categoria
    string descricao
    decimal valor
    string criadoPor
    string criadoEm
  }
```

Consultar um mês é uma única `Query`, sem varrer a tabela. Como o id começa pela data, a exclusão descobre o mês a partir dele.

## 6. Interfaces

### 6.1 API

Todas as rotas exigem token. O API Gateway encaminha `GET`, `POST`, `PUT` e `DELETE` de `/api/{proxy+}` à Lambda, que atende a estas:

| Método e rota | Entrada | O que faz |
|---|---|---|
| `GET /api/registros?mes=AAAA-MM` | Mês (padrão: atual, em UTC) | Lista os lançamentos |
| `POST /api/registros` | JSON com data, categoria, descrição e valor | Inclui |
| `DELETE /api/registros/{id}` | Id | Exclui |
| `POST /api/importar` | Texto CSV | Importa e devolve total e erros por linha |
| `GET /api/relatorio?mes=AAAA-MM` | Mês | Relatório consolidado |

Erros voltam como `{"erro": "texto"}`, com 400, 401, 404, 413 (corpo acima de 200.000 caracteres) ou 500.

### 6.2 Arquivos

| Arquivo | Formato |
|---|---|
| CSV de entrada | `data;categoria;descricao;valor`, até 500 linhas mais o cabeçalho. Regras na [especificação funcional](ESPECIFICACAO_FUNCIONAL.md#5-funcionalidades) |
| `config.json` | Gerado no deploy: `urlLogin`, `clientId`, `urlSite`, `urlSaida`, `apiBase`, `aplicacao`. Sem segredo |

### 6.3 `app.json`

| Campo | `relatorio-despesas` | `site-interno` | Regra |
|---|---|---|---|
| `nome` | `relatorio-despesas` | `site-interno` | 3 a 30 caracteres, minúsculas, números e hífen |
| `dono` | preenchido | preenchido | Identificador do responsável |
| `centroCusto` | `FIN-002` | `FIN-002` | `AAA-000` |
| `departamento` | `financeiro` | `financeiro` | |
| `criticidade` | `Departamental` | `Departamental` | `Pessoal`, `Departamental` ou `Critica` |
| `classificacao` | `Interna` | `Interna` | `Publica`, `Interna`, `Confidencial` ou `Pessoal` |
| `padrao` | `AppWebDados` | `SiteInterno` | Informativo: o `Program.cs` sempre usa `AppWebDados` |
| `solicitacao` | `SOL-0001` | `SOL-0002` | Pedido de origem |
| `orcamentoMensalUsd` | 3 | 1 | Acima de 0 e até 1.000 |

## 7. Segurança

> **Conceito: OIDC no pipeline.** O GitHub emite um token assinado para cada execução, e a AWS o troca por credenciais temporárias. Nenhuma chave da AWS fica guardada no repositório.

| Tema | Como está |
|---|---|
| Acesso | Login da plataforma com segundo fator. Toda rota da API exige token |
| Site | Bucket privado, servido só pelo CloudFront, com política de conteúdo restrita à própria origem |
| Dados | Criptografia em repouso e em trânsito |
| Permissões | Cada Lambda tem role própria, com o teto (*permission boundary*) da plataforma |
| Regras automáticas | cdk-nag e a validação da biblioteca rodam em todo `cdk synth`; fora da norma, a geração falha |
| Pipeline | Credencial temporária por OIDC; IDs de conta mascarados nos logs; permissões mínimas por job |
| Claude Code | `.claude/settings.json` bloqueia deploy direto, comandos de IAM e Organizations, edição do `app.json` e leitura de arquivos de credencial |

Encontrou um problema de segurança? Avise a equipe da Plataforma em particular, e não por *issue* pública.

## 8. Configuração

| Nome | Onde | Finalidade | Obrigatória |
|---|---|---|---|
| `TABELA` | Lambda | Nome da tabela, definido pela biblioteca | Sim |
| `INFRA_AWS_AMBIENTE`, `INFRA_AWS_APLICACAO` | Lambda | Identificação, definidas pela biblioteca | Não |
| `ambiente` | Contexto do CDK (`-c`) | `sandbox` (padrão), `dev` ou `prod` | Não |
| `emailAlerta` | Contexto do CDK (`-c`) | Destino do alerta de orçamento. Vazio: sem orçamento | Não |
| `AWS_CONTA_DEV`, `AWS_CONTA_PROD` | Variáveis do GitHub | Contas de destino. Vazias: deploy pulado | Para o deploy |
| `EMAIL_ALERTAS` | Variável do GitHub | Preenche `emailAlerta` | Não |
| `GITHUB_TOKEN` | Automático no Actions | Ler a biblioteca no GitHub Packages | Sim |

## 9. Build, implantação e operação

Os dois workflows têm só disparo manual (`workflow_dispatch`).

| Workflow | Job | Passos |
|---|---|---|
| `ci.yml` | `testes-e-synth` | Testa o modelo e cada aplicação e roda `cdk synth -c ambiente=dev` |
| `ci.yml` | `diff` | Comentaria o `cdk diff` no pull request. A condição depende do evento de pull request, que o disparo manual não traz; por isso não roda |
| `deploy.yml` | `detectar` | Valida o nome informado em `aplicacao` e confere se as contas estão configuradas |
| `deploy.yml` | `dev (<app>)` | Environment `desenvolvimento`: testes, credencial temporária, `cdk deploy`, endereço publicado |
| `deploy.yml` | `prod (<app>)` | Environment `producao`, depois de dev e da liberação: `cdk deploy` |

```mermaid
flowchart LR
  A["Disparo manual com a aplicação"] --> B["detectar"]
  B --> C["dev: testes e deploy"]
  C --> D{"Liberação do gestor"}
  D -->|"libera"| E["prod: deploy"]
  D -->|"reprova"| F["Fim sem prod"]
```

Os nomes `dev (<app>)` e `prod (<app>)` são lidos pelo Portal: não os renomeie. Um deploy não cancela o outro: o segundo espera.

| Tema | Como está |
|---|---|
| Versionamento | Pelo commit. A versão da biblioteca é fixada em `Directory.Packages.props` |
| Rollback | O CloudFormation desfaz um deploy que falha. Para voltar uma versão, reverta o commit e dispare o deploy |
| Backup | Recuperação a qualquer ponto na tabela em dev e prod; desligada no sandbox |
| Monitoramento | Alarmes de erro da Lambda e de respostas 5xx, logs com prazo e orçamento mensal |
| Remoção | Feita pela Plataforma. O piloto não garante a guarda dos dados depois dela |

**No computador do desenvolvedor** (pasta da aplicação):

```powershell
dotnet test backend/tests/App.Backend.Testes
cd infra; cdk synth -c ambiente=sandbox
```

O script `scripts/implantar-sandbox.ps1` (parâmetro `-Perfil`, padrão `infra-aws-sandbox`) testa, mostra a diferença, pede `SIM` e implanta no sandbox. O hook do Claude Code roda testes e synth antes de cada `git commit` e bloqueia o commit em caso de falha.

## 10. Testes

| Projeto | Casos | Cobre |
|---|---|---|
| `template-app` | 4 | Validação, leitura do CSV e relatório |
| `apps/relatorio-despesas` | 4 | Os mesmos |
| `apps/site-interno` | 4 | Os mesmos |

A contagem veio da leitura do código. **Os testes não foram executados nesta revisão**, porque o ambiente não tem o SDK do .NET. Não há teste do front-end, das rotas nem do acesso ao banco.

## 11. Decisões

Os registros de decisão (ADRs) ficam no repositório da plataforma. As que moldam este repositório:

| Decisão | Motivo |
|---|---|
| Plataforma e aplicações em repositórios separados (ADR-026) | Aplicações evoluem sem mexer na fundação |
| Serverless e DynamoDB por padrão (ADR-005, ADR-006) | Custo próximo de zero sem uso |
| JavaScript puro, sem build (ADR-016) | Menos dependências para manter |
| Aplicação criada por pull request (ADR-020) | Tudo passa por revisão e fica no histórico |
| Produção liberada pelo gestor no Portal (ADR-027) | Quem decide é a área, com registro |

## 12. Dívidas e lacunas

| ID | Item | Onde está |
|---|---|---|
| T-01 | O modelo ignora o campo `padrao` do `app.json` | `template-app/infra/src/App.Infra/Program.cs` |
| T-02 | O front-end lê `mensagem`, e a API devolve `erro`: a pessoa vê um texto genérico | `frontend/js/api.js` |
| T-03 | Mês e data padrão em UTC | `frontend/js/app.js`, `Funcao.cs` |
| T-04 | CSV com vírgula como separador interpreta errado o valor com vírgula decimal, e `1.234` é lido como 1,234 | `Transformacao.cs` |
| T-05 | O job `diff` do CI não é acionado | `.github/workflows/ci.yml` |
| T-06 | O código do modelo é copiado, sem mecanismo de atualização das aplicações | `apps/` |
| T-07 | Sem testes de rota, banco e front-end | `backend/tests/` |

## 13. Situação da documentação existente

| Documento | Situação | Observação |
|---|---|---|
| `README.md` | Corrigido agora | CI e deploy manuais; links dos documentos novos |
| `CLAUDE.md` | Corrigido agora | Disparo manual e citação dos documentos; regras intactas |
| `CLAUDE.md` do modelo e das aplicações | Corrigido agora | Etapa de disparo e canal de contato |
| `README.md` do modelo e das aplicações | Atual | |
| `.claude/skills/nova-app-interna/SKILL.md` (3 cópias) | Corrigido agora | Passo final: CI e deploy manuais |

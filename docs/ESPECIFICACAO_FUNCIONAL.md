# Especificação funcional das aplicações (Infra-Aws-Apps)

| Item | Valor |
|---|---|
| Sistema | Modelo de aplicação (`template-app`) e aplicações `relatorio-despesas` e `site-interno` |
| Data | 29/12/2026 |
| Versão | As aplicações não têm número de versão. Biblioteca `Marutech.InfraAws.Cdk` 0.1.7 |
| Commit de base | `47570e4` |
| Documento irmão | [Especificação técnica](ESPECIFICACAO_TECNICA.md) |

Este documento descreve o que as aplicações deste repositório fazem hoje, conforme o código. A plataforma que as sustenta (Portal, biblioteca e contas) é documentada no repositório `Infra-Aws`.

Situações: *Implementado*, *Parcial*, *Desligado por configuração* e *Previsto (não implementado)*.

## 1. Resumo

O repositório guarda as aplicações internas criadas pelo Portal Infra-Aws. Todas nascem de um modelo, o `template-app`, que já funciona como uma aplicação completa: a pessoa entra com login, registra lançamentos (data, categoria, descrição e valor), importa uma planilha em CSV e vê o relatório do mês.

| Aplicação | O que é | Situação |
|---|---|---|
| `template-app` | Modelo copiado a cada pedido aprovado. Não é implantado como aplicação | Implementado |
| `relatorio-despesas` | Lançamentos e relatório de despesas do Financeiro. Usa o modelo sem mudança | Implementado |
| `site-interno` | Pedida como site interno do Financeiro. Hoje tem o conteúdo do modelo e uma página de demonstração | Parcial |

Se cada uma está no ar neste momento é *a confirmar*: o código não diz.

## 2. Escopo

**Faz:** login corporativo com segundo fator, registro e exclusão de lançamentos, importação de CSV, relatório por categoria e por dia, publicação em dev e prod pelo pipeline.

**Não faz:** edição de lançamento, anexos, exportação, envio de e-mail, aprovação de despesa, perfis dentro da aplicação, busca por período maior que um mês.

## 3. Perfis e permissões

As aplicações não têm perfis próprios. Quem tem login na plataforma usa todas as funções, sobre uma lista única e compartilhada.

| Ação | Visitante sem login | Pessoa com login |
|---|---|---|
| Abrir as telas | É levado ao login | Sim |
| Ver, incluir e excluir lançamentos | Não | Sim |
| Importar CSV | Não | Sim |
| Ver o relatório | Não | Sim |

No ciclo de desenvolvimento há mais três papéis:

| Papel | O que faz |
|---|---|
| Desenvolvedor da aplicação | Muda front-end e back-end da pasta `apps/<nome>/`, com apoio do Claude Code |
| Revisor | Aprova o pull request |
| Gestor do departamento | Libera a produção pelo Portal |

## 4. Telas e fluxos

| Tela | Endereço | Conteúdo | Onde está |
|---|---|---|---|
| Lançamentos | `#/lancamentos` | Formulário e lista do mês | `frontend/js/app.js` |
| Importar CSV | `#/importar` | Escolha do arquivo e resultado | `frontend/js/app.js` |
| Relatório | `#/relatorio` | Totais, categorias e dias do mês | `frontend/js/app.js` |
| Página de teste | `/teste.html` | Página estática de demonstração, só em `site-interno`, sem link no menu | `apps/site-interno/frontend/teste.html` |

```mermaid
flowchart LR
  A["Abre o endereço"] --> B{"Tem sessão?"}
  B -->|"não"| C["Login com segundo fator"]
  C --> D["Lançamentos"]
  B -->|"sim"| D
  D --> E["Importar CSV"]
  D --> F["Relatório"]
  E --> F
```

## 5. Funcionalidades

Tudo nesta seção vale para o modelo e para as duas aplicações, que compartilham o mesmo código.

### RF-ACE-01: Entrar e sair

- **O que faz:** leva ao login da plataforma, em português, e volta para a aplicação. Sair encerra a sessão.
- **Regras:** o segundo fator é exigido pela plataforma. A sessão dura até 1 hora e vale só para a aba aberta. Sessão vencida leva a novo login.
- **Situação:** Implementado. **Onde está:** `frontend/js/auth.js`.

### RF-LAN-01: Listar lançamentos do mês

- **O que faz:** mostra os lançamentos do mês escolhido.
- **Regra:** o mês padrão é o atual, calculado em UTC. No fim do último dia do mês, à noite, a tela já pode abrir no mês seguinte.
- **Situação:** Implementado.

### RF-LAN-02: Incluir lançamento

| Campo | Regra |
|---|---|
| Data | Obrigatória, no formato `AAAA-MM-DD` |
| Categoria | Obrigatória, até 60 caracteres. A primeira letra vira maiúscula e as demais, minúsculas |
| Descrição | Até 200 caracteres |
| Valor | Maior que zero e até 1.000.000 |

- **Efeito:** grava com a autoria e o horário.
- **Situação:** Implementado. **Onde está:** `backend/src/App.Backend/`.

### RF-LAN-03: Excluir lançamento

- **O que faz:** apaga um lançamento da lista. A exclusão é definitiva.
- **Situação:** Implementado.

### RF-IMP-01: Importar CSV

- **Entrada:** arquivo de texto com as colunas `data;categoria;descricao;valor`.
- **Regras:**

| ID | Regra |
|---|---|
| RN-IMP-01 | Separador `;` ou `,`. Use `;` quando o valor tiver vírgula decimal |
| RN-IMP-02 | O cabeçalho é opcional: a primeira linha é ignorada se começar com "data" |
| RN-IMP-03 | Aceita data `AAAA-MM-DD` ou `DD/MM/AAAA` |
| RN-IMP-04 | Até 500 linhas por arquivo, mais o cabeçalho, e 200.000 caracteres por envio |
| RN-IMP-05 | Linha com erro é informada pelo número e não impede as demais |
| RN-IMP-06 | O valor aceita `1234,50`, `1.234,50` ou `1234.50`. Não use ponto de milhar sem os centavos: `1.234` é lido como 1,234 |

- **Efeito:** mostra quantas linhas entraram e a lista de erros. Importar duas vezes o mesmo arquivo duplica os lançamentos.
- **Situação:** Implementado.

### RF-REL-01: Relatório do mês

- **O que faz:** mostra total, quantidade, maior lançamento, soma por categoria com percentual (uma casa) e soma por dia.
- **Situação:** Implementado. Só na tela, sem exportação.

### RF-CIC-01: Nascimento da aplicação

- **O que faz:** depois da aprovação, o Portal abre um pull request com `apps/<nome>/`, cópia do modelo, e um `app.json` com os dados do pedido.
- **Regra:** o `app.json` é gerado pelo Portal e não se edita à mão.
- **Situação:** Parcial. O campo `padrao` é informativo: o modelo sempre entrega site, API e banco, seja qual for o padrão pedido. É o caso de `site-interno`.

### RF-CIC-02: Verificação (CI)

- **O que faz:** testa o modelo e as aplicações e confere se a infraestrutura segue as regras da plataforma.
- **Regra:** o disparo é manual, na aba *Actions*.
- **Situação:** Parcial. O comentário com a diferença de infraestrutura no pull request existe no arquivo, mas não é acionado no modo manual.

### RF-CIC-03: Implantação

- **O que faz:** alguém dispara o deploy com o nome da aplicação. Dev é publicado primeiro; prod espera a liberação.
- **Situação:** Implementado. Se as contas não estiverem configuradas no GitHub, o deploy é pulado.

### RF-CIC-04: Apoio do Claude Code

- **O que faz:** cada aplicação traz instruções, uma skill (`nova-app-interna`) e uma verificação que roda antes de cada commit. Se os testes ou a conferência da infraestrutura falham, o commit é bloqueado.
- **Situação:** Implementado. **Onde está:** `.claude/` de cada aplicação.

### RF-CIC-05: Teste na conta sandbox

- **O que faz:** um script roda os testes, mostra o que será criado, pede a palavra `SIM` e implanta na conta de testes.
- **Situação:** Implementado. **Onde está:** `scripts/implantar-sandbox.ps1`.

## 6. Ciclos de vida

```mermaid
stateDiagram-v2
  [*] --> Pedido
  Pedido --> PullRequest: aprovado no Portal
  PullRequest --> Main: CI manual e revisão
  Main --> Dev: deploy disparado
  Dev --> AguardandoLiberacao: dev concluído
  AguardandoLiberacao --> Prod: liberado
  AguardandoLiberacao --> Dev: reprovado
  Prod --> Main: nova mudança
```

O lançamento não tem estados: existe até ser excluído.

## 7. Notificações, relatórios e arquivos

| Item | Situação |
|---|---|
| E-mails da aplicação | Não há |
| Alerta de orçamento e de erros da API | Enviado pela plataforma ao responsável configurado |
| Relatório | Na tela, por mês |
| Importação | CSV |
| Exportação | Não há |

## 8. Requisitos não funcionais

| Tema | Como está |
|---|---|
| Idioma | Português do Brasil |
| Segurança | Login com segundo fator, dados cifrados, site sem recurso externo |
| Custo | Sem servidor ligado. Orçamento mensal por aplicação: 3 dólares (`relatorio-despesas`) e 1 dólar (`site-interno`) |
| Disponibilidade | Melhor esforço, sem compromisso formal |
| Classificação dos dados | As duas aplicações estão declaradas como *Interna*. Não use para dados pessoais ou confidenciais |

## 9. Lacunas e divergências

| ID | Lacuna |
|---|---|
| L-01 | `site-interno` foi pedida como site, mas entrega a tela de lançamentos do modelo |
| L-02 | Mensagens de validação do servidor aparecem na tela como um erro genérico |
| L-03 | O mês e a data padrão usam UTC, e não o horário de Brasília |
| L-04 | Na importação, vírgula como separador conflita com valor decimal com vírgula: a linha pode entrar com valor errado, sem aviso. Confira o relatório depois de importar |
| L-05 | Não há edição nem exportação de lançamentos |
| L-06 | O CI não comenta a diferença de infraestrutura no pull request |

## 10. Glossário

| Termo | Significado |
|---|---|
| CI | Verificação do código no GitHub |
| dev, prod, sandbox | Ambientes de teste, de uso real e de experimento |
| Guardrail | Regra automática que barra infraestrutura fora do padrão |
| Lançamento | Registro com data, categoria, descrição e valor |
| Portal | Sistema em que se pede e se aprova uma aplicação |
| Pull request | Proposta de mudança no código, para revisão |
| Template | Modelo copiado para cada aplicação nova |

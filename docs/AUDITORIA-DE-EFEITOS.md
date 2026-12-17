# Auditoria: tudo o que o app faz fora dele

"Trava" = `TravaDeSeguranca`: fora do Windows Sandbox a simulação é forçada (enquanto `LiberadoForaDoSandbox == false`).
A coluna "Prova" cita o teste que cobre; **"sem teste"** significa que não há teste automático e a afirmação vem só da leitura do código.

| # | Ação com efeito fora do app | Onde | Passa pela trava? | Prova |
| --- | --- | --- | --- | --- |
| 1 | Mover pasta para a quarentena | `OperacoesDestrutivas` → `ExecutorReal` | Sim (`Simulacao`) | `Simulacao_de_pasta_nao_chama_o_executor`; `Fora_do_Sandbox_nada_e_movido_mesmo_pedindo_remocao_real` (`TravaDeSegurancaTests`) |
| 2 | Exportar (`reg export`) e apagar chave | idem | Sim | `Simulacao_de_chave_nao_chama_o_executor` |
| 3 | Apagar valor de registro (Run etc.) | idem | Sim | `Simulacao_de_valor_nao_chama_o_executor` |
| 4 | Restaurar pasta / chave / valor (`Directory.Move`, `reg import`, `SetValue`) | idem | Sim | `Simulacao_de_restauracao_nao_chama_o_executor` (só o caso pasta; chave e valor: **sem teste** de simulação, o `if (Simulacao)` está no código) |
| 5 | Apagar definitivamente | idem | Sim | `Simulacao_de_apagar_definitivamente_nao_chama_o_executor` (caso pasta) |
| 6 | Criar a pasta da quarentena e a pasta `%ProgramData%\KillPilot` com ACL (`SetAccessControl`) | `PrepararPastaDeDados` / `CriarPastaDaQuarentena` | Sim: só são chamadas depois do teste de simulação | Os testes de simulação acima afirmam `executor.Chamadas` vazio (inclui `CriarPasta`/`ProtegerPastaDeDados`). A ACL em si só é exercida no Sandbox (`testes-acl.txt`) |
| 7 | `ReconciliarPendentes` (mexe só no manifesto) | `OperacoesDestrutivas` | Não faz nada em simulação | `Reconciliar_nao_faz_nada_em_simulacao` |
| 8 | **Executar o desinstalador oficial** (`Process.Start`) | `DesinstaladorOficial` via `ILancadorDeProcessos` | **Sim** (novo): `FluxoDeDesinstalacao.Criar` passa `operacoes.Simulacao` (já com a trava) | `Em_simulacao_o_desinstalador_oficial_nao_e_lancado`; `Fluxo_com_simulacao_pedida_nao_lanca_processo_nem_cria_ponto`; `Fluxo_fora_do_Sandbox_mesmo_pedindo_simulacao_desligada_continua_sem_lancar_nem_criar_ponto` (pulado dentro do Sandbox) |
| 9 | **Criar ponto de restauração** (WMI `CreateRestorePoint`) | `PontoDeRestauracao` | **Sim** (novo): em simulação nem consulta o Windows | `Em_simulacao_o_ponto_de_restauracao_nao_e_criado_nem_consultado` e os dois testes de fluxo acima |
| 10 | Leitura do ponto de restauração / limite de frequência (`SystemRestore`, registro) | `RestauracaoWmi` | Só é chamada fora da simulação | idem (o fake falha se chamado) |
| 11 | Gravar `configuracoes.json` (`%ProgramData%\KillPilot`, cria a pasta) | `ConfiguracoesDoApp.Salvar` | **Não**: são preferências do próprio app, não dados do usuário. Não há como o usuário ligar a remoção real por aqui: a trava ignora a configuração fora do Sandbox | `ConfiguracoesTests` (formato); `Fora_do_Sandbox_pedir_simulacao_desligada_continua_em_simulacao` |
| 12 | Gravar manifesto (+ `.bak`) | `GerenciadorManifesto` | Não (metadados do app). Só é chamado por operações que já passaram pela simulação | `ProtecaoDasOperacoesTests` conferem `Manifesto().Itens()` vazio em simulação |
| 13 | Gravar o log de texto (cria `logs\`) | `LogDeOperacoes` | Não (exigência do app) | **sem teste** específico |
| 14 | Abrir a pasta de instalação no Explorer (`Process.Start`) | `ProgramasViewModel` | Não (só leitura) | **sem teste** |
| 15 | Criar chave `KillPilotTeste*` (PoC) | `VerificacaoDeRegistro` (internal, só testes/Debug) | Próprio escopo de teste: recusa se não for escopo de teste ou nome ≠ `KillPilotTeste*` | `PocDeRegistroTests` |
| 16 | `--poc`, `--captura`, `--testar-ponto-restauracao` | `ModoSemJanela`, `App` | **Só existem na build Debug**; a Release é checada em `publicar.ps1` | Verificação de strings no `publicar.ps1` (não é teste xUnit) |
| 17 | Registro e disco **só lidos** (programas, varredura, detecção de Sandbox) | `LeitorProgramas`, `VarreduraResiduos`, `DeteccaoDeSandbox` | n/a (leitura) | `ListaDeProgramasTests`, `VarreduraResiduosTests` |

**Guarda estrutural:** `AuditoriaDeEfeitosTests` falha se qualquer API de apagar/mover/registrar/lançar processo aparecer em arquivo
fora desta lista, e se uma operação destrutiva (`Delete`, `Move`, `DeleteSubKey`, `Kill`) aparecer fora do executor (exceto o
`.bak`/temporário do manifesto e o do `configuracoes.json`, que são arquivos do próprio app).

## O que a auditoria mudou
- Itens 8 e 9 **não** passavam pela trava (o desinstalador era chamado sempre que a interface pedia, e o ponto era criado sempre).
  Agora passam, e há lançador/sistema falsos que falham se chamados.
- `VerificacaoDeRegistro` deixou de ser pública e ganhou trava própria (criava chaves direto, fora do executor).
- `--testar-ponto-restauracao` virou só-Debug (na Release, `new PontoDeRestauracao` é sempre simulado).

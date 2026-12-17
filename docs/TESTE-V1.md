# Teste da V1 (host + Windows Sandbox)

> **A remoção real só acontece no Windows Sandbox. Nunca no seu PC.** Fora do Sandbox o app fica em modo
> simulação (trava no Core: `TravaDeSeguranca`). Fechar o Sandbox apaga tudo que está dentro dele; os resultados
> são gravados direto na pasta `resultados\` do repositório (fora do git).

Eu (Claude) rodo tudo o que não precisa de administrador. Você faz só o que está marcado como **VOCÊ**.

## 1. Preparar o pacote (eu faço)

```powershell
.\scripts\publicar.ps1                      # zip Release (app + testes) e app Debug só para o verificar-host
.\scripts\sandbox\baixar-instaladores.ps1   # 7-Zip, VLC, Notepad++ e Discord oficiais (hash conferido pelo winget)
```

## 2. Verificar o host (VOCÊ, uma vez, como administrador)

Em um PowerShell **como administrador**, na raiz do repositório:

```powershell
.\scripts\host\verificar-host.ps1
```

O script: habilita o recurso Windows Sandbox (se faltar), roda a prova de conceito do registro (`--poc`, só chaves
`KillPilotTeste*`), cria o ponto de restauração duas vezes, roda a suíte elevada (as classes de executor real devem
sair **puladas** quando elevado fora do Sandbox) e grava tudo em `resultados\host\`.

O que você deve ver: **PoC PASSOU**, ponto 1 = **Criado**, ponto 2 = **LimiteDeFrequencia**, suíte sem falhas. Se ele
disser que precisa **reiniciar** (o recurso do Sandbox acabou de ser habilitado), reinicie e rode de novo.

## 3. Rodar o teste no Sandbox (VOCÊ: só abrir e fechar)

```powershell
.\scripts\sandbox\abrir-sandbox.ps1          # (com -ComRede só se o Discord pedir internet)
```

O Sandbox faz tudo sozinho (LogonCommand → `preparar-no-sandbox.ps1`):

1. registra o ambiente e **os sinais de detecção do Sandbox** em `preparacao.log`;
2. confere o SHA-256 do zip e dos instaladores e instala 7-Zip, VLC, Notepad++ e Discord;
3. extrai o KillPilot em `C:\KillPilot`;
4. roda `rodar-testes.ps1 -Automatico` como administrador:
   - **primeiro**, o teste de ponta a ponta (`FluxoV1SandboxTests`, categoria `V1Sandbox`, só com Sandbox detectado):
     (A) move a pasta do Notepad++ para a quarentena, restaura e **abre** o programa; (B) remove os 4 programas pelo
     desinstalador oficial e manda os resíduos marcados para a quarentena; (C) confere o manifesto e que as pastas
     sumiram; (D) restaura um resíduo e confere;
   - depois, o resto da suíte e o teste de ACL da quarentena;
5. copia os resultados para o seu PC e mostra **"CONCLUÍDO, pode fechar o Sandbox."**

Quando aparecer essa mensagem, **feche o Sandbox**. Eu leio os arquivos em `resultados\sandbox\`:
`CONCLUIDO.txt`, `preparacao.log`, `testes-v1.txt`, `testes-completo.txt`, `testes-acl.txt`, `testes-resumo.json`
(`v1PontaAPontaPassou`, `aclPassou`, `suiteSemFalhas`, `pulouPorForaDoSandbox`).

## Por que o "restaurar e abrir" é feito com o Notepad++ antes de desinstalar

O desinstalador oficial **remove o programa de verdade**; depois dele não existe executável para abrir. O que a
quarentena protege são os **resíduos** e as pastas movidas pelo app. Por isso o teste (A) move a pasta de um programa
ainda instalado, restaura e prova que ele abre. O teste (D) prova a restauração dos resíduos reais.

## Critério de pronto

`v1PontaAPontaPassou = true`, `suiteSemFalhas = true`, `aclPassou = true`, `pulouPorForaDoSandbox = false`.

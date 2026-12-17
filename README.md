# KillPilot

Desinstalador para Windows que remove programas por completo, incluindo os
arquivos, pastas e chaves de registro que o desinstalador padrão deixa para trás.

Projeto pessoal, feito para uso próprio e público no GitHub. Quem quiser pode
baixar e usar por conta própria.

> **Aviso:** o KillPilot é fornecido "como está", sem garantia de nenhum tipo.
> Ele apaga arquivos e altera o registro do Windows; o uso é por conta e risco
> de quem baixar.

## O que o app faz

1. **Programas:** lista o que está instalado (filtros Todos, Grandes ≥ 500 MB e Recentes, últimos 30 dias; busca e ordenação).
2. **Desinstalar em 4 passos:** Confirmar → Remover (cria um ponto de restauração e roda o desinstalador **do próprio programa**,
   esperando a árvore inteira de processos) → Resíduos (arquivos, pastas e chaves de registro que sobraram, com selo
   Seguro / Provável / Verificar; só os Seguros vêm marcados) → Concluído.
3. **Quarentena:** nada é apagado de vez. Pastas vão para uma quarentena no mesmo disco; chaves são exportadas para `.reg`
   antes. Cada item pode ser **restaurado** em **Histórico e quarentena** (contador de 30 dias; âmbar a partir do dia 7;
   "Prazo vencido" depois do dia 30). Apagar definitivamente exige marcar "Entendi que não dá para desfazer".
4. **Configurações:** tema, modo simulação, ponto de restauração e a lista de proteção (somente leitura).

**Segurança em resumo:** modo simulação **ligado por padrão**; uma lista de proteção fixa no código (Windows, System32,
Program Files, perfis, drivers, componentes da Microsoft, chaves raiz do registro) que a interface não desliga; uma única
classe faz toda operação destrutiva; log de cada operação em `%ProgramData%\KillPilot\logs`. Detalhes das regras de resíduos
em [docs/RESIDUOS.md](docs/RESIDUOS.md).

## Situação

V1 em validação final: a remoção real só é liberada depois da aprovação das regras de resíduos e do teste de ponta a ponta no
Windows Sandbox. Até lá, fora do Sandbox, o app permanece em modo simulação (trava no Core). Escopo, marcos e critério de
pronto estão em [docs/ARQUITETURA.md](docs/ARQUITETURA.md).

### O que a V1 não toca

HKCR, CLSID/COM, serviços, drivers e tarefas agendadas (Serviços e Tarefas ficam para a V1.1). Também não faz seleção em
lote, mapa de discos, Store nem extensões.

## Documentação

- [Arquitetura, escopo da V1, marcos e testes](docs/ARQUITETURA.md)
- [Listagem de programas (critérios e filtros)](docs/PROGRAMAS.md)
- [Resíduos: regras de classificação](docs/RESIDUOS.md)
- [Quarentena e restauração](docs/QUARENTENA.md)
- [Como testar a V1 (host + Windows Sandbox)](docs/TESTE-V1.md)
- [Resumo das regras de resíduos](docs/RESUMO-REGRAS.md)
- [Identidade visual](docs/IDENTIDADE-VISUAL.md)

## Download

As versões saem no [GitHub Releases](https://github.com/stfl-guilherme/KillPilot/releases)
como um `.zip` portátil, sem instalador. Cada release traz o hash SHA-256 do
arquivo; confira antes de abrir:

```powershell
Get-FileHash .\KillPilot.zip -Algorithm SHA256
```

### Aviso do SmartScreen

O executável não tem assinatura de código. Na primeira execução, o Windows
SmartScreen mostra "O Windows protegeu o computador" com editor desconhecido.
Para abrir mesmo assim, clique em **Mais informações** e depois em
**Executar assim mesmo**. Faça isso só se o hash do `.zip` conferir com o
publicado no release.

O KillPilot roda como administrador, então o Windows também pede confirmação
(UAC) toda vez que ele abre.

### Limitações conhecidas

- **TOCTOU na checagem de link/junção:** entre conferir que uma pasta não é link e movê-la há uma janela de milissegundos;
  exigiria outro processo malicioso já rodando no PC (ver [docs/ARQUITETURA.md](docs/ARQUITETURA.md)).
- Resíduos só em arquivos/pastas e registro (não serviços nem tarefas).
- **Programas instalados só para o usuário (HKCU) de outras contas** não são listados.

#### Programas instalados só para o usuário

Programas instalados apenas para um usuário (como o Discord) ficam no `HKCU`.
Como o app roda como administrador, ele lê o `HKCU` da conta que o elevou. Se
você abrir o KillPilot com um usuário padrão digitando a senha de outro
administrador, ele verá os programas do administrador, não os seus. Use uma
conta de administrador para ver e remover esses programas.

## Desenvolvimento

Requisitos: Windows 11, .NET 10 SDK e Visual Studio Community 2026 com a carga
de trabalho de desenvolvimento .NET para desktop (inclui os modelos WinUI).

Depois de clonar, ative os hooks do repositório (essa configuração não vem
junto com o clone):

```powershell
git config core.hooksPath .githooks
```

### Depurar como administrador

O `app.manifest` exige `requireAdministrator`, então o app só inicia elevado.
Se o Visual Studio não estiver elevado, o F5 falha com "a operação solicitada requer elevação".

1. Feche o Visual Studio.
2. Clique com o botão direito no atalho, **Executar como administrador**, e abra `KillPilot.slnx`.
3. Deixe `KillPilot.App` como projeto de inicialização e aperte F5 (perfil não empacotado).

Pela linha de comando, num terminal aberto como administrador:

```powershell
dotnet run --project src/KillPilot.App
dotnet run --project tests/KillPilot.Tests
```

O .NET SDK é fixado em 10.0.x pelo `global.json` (o Visual Studio 2026 também instala o .NET 11).

Para gerar o pacote portátil (x64, self-contained): `.\scripts\publicar.ps1`. Para o teste no Windows Sandbox: `.\scripts\sandbox\baixar-instaladores.ps1` e depois `.\scripts\sandbox\abrir-sandbox.ps1` (detalhes em `docs/TESTE-V1.md`).

### Como testar

- Suíte: `dotnet run --project tests/KillPilot.Tests` (os testes que usam o executor real pulam com "requer o Windows Sandbox"
  ou rodam só em pastas `%TEMP%\KillPilotTeste-*` e chaves `KillPilotTeste*`).
- **Remoção real só no Windows Sandbox, nunca no seu PC.** Roteiro completo em [docs/TESTE-V1.md](docs/TESTE-V1.md):
  `scripts\host\verificar-host.ps1` (host, como administrador) e `scripts\sandbox\abrir-sandbox.ps1`.
- Builds Debug trazem os modos `--poc` e `--captura` (só para verificação e capturas de tela); a Release distribuída não os tem.
- Capturas de tela dos marcos: `docs/capturas/`.

## Licença

MIT. Veja o arquivo [LICENSE](LICENSE).

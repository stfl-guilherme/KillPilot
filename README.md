# KillPilot

Desinstalador para Windows que remove programas por completo, incluindo os
arquivos, pastas e chaves de registro que o desinstalador padrão deixa para trás.

Projeto pessoal, feito para uso próprio e público no GitHub. Quem quiser pode
baixar e usar por conta própria.

> **Aviso:** o KillPilot é fornecido "como está", sem garantia de nenhum tipo.
> Ele apaga arquivos e altera o registro do Windows; o uso é por conta e risco
> de quem baixar.

## Situação

Em desenvolvimento. A primeira versão (V1) ainda não foi lançada. Escopo,
marcos e critério de pronto estão em [docs/ARQUITETURA.md](docs/ARQUITETURA.md).

## Documentação

- [Arquitetura, escopo da V1, marcos e testes](docs/ARQUITETURA.md)
- [Listagem de programas (critérios e filtros)](docs/PROGRAMAS.md)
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

### Limitação: programas instalados só para o usuário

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

Testes manuais são feitos sempre em máquina virtual (VirtualBox ou Windows
Sandbox), nunca na máquina principal. Detalhes em
[docs/ARQUITETURA.md](docs/ARQUITETURA.md#testes).

## Licença

MIT. Veja o arquivo [LICENSE](LICENSE).
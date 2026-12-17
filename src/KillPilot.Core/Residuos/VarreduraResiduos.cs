using KillPilot.Core.Programas;
using KillPilot.Core.Protecao;
using Microsoft.Win32;

namespace KillPilot.Core.Residuos;

/// <summary>
/// Procura o que sobra de um programa (docs/RESIDUOS.md). SOMENTE LEITURA: nunca apaga nem move
/// nada; só descreve candidatos e o selo de cada um.
/// </summary>
public sealed class VarreduraResiduos
{
    /// <summary>Regra F9.</summary>
    public const long LimiteGrandeBytes = 500L * 1024 * 1024;

    private enum TipoDeRaiz
    {
        Programas,
        DadosDoUsuario,
        MenuIniciar,
    }

    private readonly ISistemaDeArquivos _arquivos;
    private readonly IRegistro _registro;
    private readonly AmbienteDoSistema _ambiente;
    private readonly ListaProtecao _protecao;

    public VarreduraResiduos(ISistemaDeArquivos arquivos, IRegistro registro, AmbienteDoSistema ambiente)
    {
        _arquivos = arquivos;
        _registro = registro;
        _ambiente = ambiente;
        _protecao = new ListaProtecao(ambiente);
    }

    public static VarreduraResiduos Padrao() =>
        new(new SistemaDeArquivosReal(), new RegistroReal(), AmbienteDoSistema.Atual());

    public IReadOnlyList<Residuo> Executar(
        ProgramaInstalado alvo,
        IReadOnlyList<ProgramaInstalado> todos,
        CancellationToken cancelamento = default)
    {
        var id = new IdentidadePrograma(alvo, _ambiente, _arquivos);
        var outros = todos
            .Where(p => !(p.NomeChave == alvo.NomeChave && p.Origem == alvo.Origem))
            .ToArray();
        id.RestringirPastaDoPrograma(PastaConfiavel(id, outros));

        var pastas = VarrerPastas(id, alvo, outros, cancelamento);
        var registro = VarrerRegistro(id, outros, cancelamento);

        var candidatos = pastas.Concat(registro).ToList();
        return [.. candidatos
            .Where(a => !candidatos.Any(b => Contido(a, b)))
            .OrderBy(r => r.Tipo == TipoResiduo.Pasta ? 0 : 1)
            .ThenBy(r => r.Selo)
            .ThenBy(r => r.Caminho, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>True se <paramref name="a"/> está dentro de <paramref name="b"/> (mover b já leva a junto; só quando b está marcado por padrão, senão o usuário perderia a escolha de a), em qualquer ordem de descoberta.</summary>
    private static bool Contido(Residuo a, Residuo b) =>
        !ReferenceEquals(a, b) && b.Selo == SeloResiduo.Seguro && a.Tipo == b.Tipo && a.Tipo != TipoResiduo.ValorRegistro
        && a.Caminho.StartsWith(b.Caminho.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase);

    // ================================================================ arquivos e pastas

    private List<Residuo> VarrerPastas(IdentidadePrograma id, ProgramaInstalado alvo, ProgramaInstalado[] outros, CancellationToken ct)
    {
        var instaladosDeOutros = outros
            .Select(p => p.LocalInstalacao?.Trim().Trim('"'))
            .Where(l => !string.IsNullOrWhiteSpace(l) && Path.IsPathRooted(l))
            .Select(l => Path.TrimEndingDirectorySeparator(l!))
            .Concat(outros
                .Select(o => new IdentidadePrograma(o, _ambiente, _arquivos).PastaDoPrograma)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => Path.TrimEndingDirectorySeparator(p!)))
            .ToArray();

        var aceitos = new List<Residuo>();
        var caminhos = new List<string>();

        bool PodeEntrar(string pasta)
        {
            if (!_arquivos.PastaExiste(pasta) || _protecao.EhCaminhoProtegido(pasta))
            {
                return false;
            }

            // Regra 3: nada que seja, contenha ou esteja dentro da pasta de outro programa.
            if (instaladosDeOutros.Any(o => Igual(o, pasta) || Comandos.EstaDentro(o, pasta) || Comandos.EstaDentro(pasta, o)))
            {
                return false;
            }

            // Regra 8: sem duplicatas e sem itens dentro de outro item já listado.
            return !caminhos.Any(c => Igual(c, pasta) || Comandos.EstaDentro(pasta, c));
        }

        void Adicionar(string pasta, SeloResiduo selo, string regra, string motivo)
        {
            caminhos.Add(pasta);
            aceitos.Add(new Residuo(TipoResiduo.Pasta, pasta, selo, regra, motivo));
        }

        // F1
        if (id.InstallLocation is { } instalacao && PodeEntrar(instalacao))
        {
            if (F1EmLocalConhecido(instalacao) && !UltimaPastaEGenerica(instalacao))
            {
                Adicionar(instalacao, SeloResiduo.Seguro, "F1", "Pasta de instalação do programa");
            }
            else
            {
                Adicionar(instalacao, SeloResiduo.Verificar, "F1", "Pasta de instalação do programa, mas fora das pastas de programas conhecidas (ou funda demais)");
            }
        }

        foreach (var (raiz, tipo) in RaizesDeBusca())
        {
            ct.ThrowIfCancellationRequested();
            if (!_arquivos.PastaExiste(raiz))
            {
                continue;
            }

            foreach (var nivel1 in _arquivos.Subpastas(raiz))
            {
                var nome1 = Path.GetFileName(nivel1);
                var c1 = id.Casar(nome1);

                if (id.EhEditor(nome1) && tipo != TipoDeRaiz.MenuIniciar)
                {
                    var achouFilho = false;
                    foreach (var nivel2 in _arquivos.Subpastas(nivel1))
                    {
                        if (id.Casar(Path.GetFileName(nivel2)) == Casamento.Exato && PodeEntrar(nivel2))
                        {
                            achouFilho = true;
                            var (selo, regra, motivo) = Classificar(tipo, Casamento.EditorPrograma, haOutrosDoEditor: false);
                            Adicionar(nivel2, selo, regra, motivo);
                        }
                    }

                    if (!achouFilho && c1 == Casamento.SoEditor && PodeEntrar(nivel1))
                    {
                        var haOutros = outros.Any(o => Normalizador.Compacto(Normalizador.TokensDoEditor(o.Editor)) == id.EditorCompacto);
                        var (selo, regra, motivo) = Classificar(tipo, Casamento.SoEditor, haOutros);
                        Adicionar(nivel1, selo, regra, motivo);
                    }

                    continue;
                }

                if (c1 == Casamento.Nenhum || !PodeEntrar(nivel1))
                {
                    continue;
                }

                if (tipo == TipoDeRaiz.MenuIniciar && c1 is not (Casamento.Exato or Casamento.Contem))
                {
                    continue;
                }

                var outrosDoEditor = outros.Any(o => Normalizador.Compacto(Normalizador.TokensDoEditor(o.Editor)) == id.EditorCompacto);
                var (seloFinal, regraFinal, motivoFinal) = Classificar(tipo, c1, outrosDoEditor);
                Adicionar(nivel1, seloFinal, regraFinal, motivoFinal);
            }
        }

        return [.. aceitos.Select(r => AplicarSalvaguardas(r, ct))];
    }

    private static (SeloResiduo Selo, string Regra, string Motivo) Classificar(TipoDeRaiz tipo, Casamento casamento, bool haOutrosDoEditor)
    {
        if (tipo == TipoDeRaiz.MenuIniciar)
        {
            return casamento == Casamento.Exato
                ? (SeloResiduo.Seguro, "F3", "Pasta do programa no Menu Iniciar")
                : (SeloResiduo.Provavel, "F6", "O nome da pasta contém o nome do programa");
        }

        return casamento switch
        {
            Casamento.Exato or Casamento.EditorPrograma when tipo == TipoDeRaiz.Programas =>
                (SeloResiduo.Seguro, "F2", "Pasta com o nome do programa"),
            Casamento.Exato or Casamento.EditorPrograma =>
                (SeloResiduo.Provavel, "F4", "Dados do usuário com o nome do programa; pode ter configurações"),
            Casamento.Contem => (SeloResiduo.Provavel, "F6", "O nome da pasta contém o nome do programa"),
            Casamento.SoEditor when !haOutrosDoEditor =>
                (SeloResiduo.Provavel, "F5", "Pasta do editor; nenhum outro programa dele está instalado"),
            Casamento.SoEditor => (SeloResiduo.Verificar, "F7", "Pasta do editor; outros programas dele ainda estão instalados"),
            _ => (SeloResiduo.Verificar, "F8", "O nome da pasta é parecido com o do programa"),
        };
    }

    /// <summary>
    /// F1 só vale como Seguro se a pasta está até 2 níveis abaixo de uma pasta de programas/dados conhecida
    /// (Program Files, ProgramData, AppData...). InstallLocation é texto livre do registro: "D:\Games" ou uma
    /// pasta de projetos não pode virar "Seguro" já marcado.
    /// </summary>
    /// <summary>F1 cuja última pasta tem nome genérico (Games, Documents, Tools...) vira Verificar.</summary>
    private static bool UltimaPastaEGenerica(string pasta) =>
        NomesGenericos.EstaNaLista(Normalizador.Compacto(Normalizador.TokensDoNome(Path.GetFileName(Path.TrimEndingDirectorySeparator(pasta)))));

    private bool F1EmLocalConhecido(string instalacao)
    {
        foreach (var (raiz, tipo) in RaizesDeBusca())
        {
            if (tipo != TipoDeRaiz.MenuIniciar && Comandos.EstaDentro(instalacao, raiz))
            {
                var relativo = Path.GetFullPath(instalacao)[(Path.TrimEndingDirectorySeparator(Path.GetFullPath(raiz)).Length + 1)..];
                if (relativo.Split('\\').Length <= 2)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Calcula o tamanho e aplica F10 e F9 (os dois valem também para o F1).</summary>
    private Residuo AplicarSalvaguardas(Residuo r, CancellationToken ct)
    {
        var tamanho = _arquivos.TamanhoDaPasta(r.Caminho, ct);
        var resultado = r with { TamanhoBytes = tamanho };
        var entradas = _arquivos.Entradas(r.Caminho, ArquivosDeUsuario.Profundidade, ArquivosDeUsuario.MaximoDeEntradas).ToList();
        if (ArquivosDeUsuario.Contem(entradas))
        {
            return resultado with
            {
                Selo = SeloResiduo.Verificar,
                Regra = $"{r.Regra}+F10",
                Motivo = $"{r.Motivo}. Contém arquivos do usuário (documentos, vídeos, saves, bancos de dados ou e-mail)",
            };
        }

        // Falha FECHADA: se não deu para olhar tudo, não se pode dizer que não há arquivos do usuário.
        if (entradas.Count >= ArquivosDeUsuario.MaximoDeEntradas || tamanho is null)
        {
            return resultado with
            {
                Selo = SeloResiduo.Verificar,
                Regra = $"{r.Regra}+F10",
                Motivo = $"{r.Motivo}. Análise incompleta (pasta muito grande ou ilegível)",
            };
        }

        if (tamanho > LimiteGrandeBytes && r.Selo != SeloResiduo.Verificar)
        {
            return resultado with
            {
                Selo = r.Selo == SeloResiduo.Seguro ? SeloResiduo.Provavel : SeloResiduo.Verificar,
                Regra = $"{r.Regra}+F9",
                Motivo = $"{r.Motivo}. Pasta grande (mais de 500 MB)",
            };
        }

        return resultado;
    }

    private IEnumerable<(string Caminho, TipoDeRaiz Tipo)> RaizesDeBusca()
    {
        var a = _ambiente;
        yield return (a.ProgramFiles, TipoDeRaiz.Programas);
        if (!string.Equals(a.ProgramFiles, a.ProgramFilesX86, StringComparison.OrdinalIgnoreCase))
        {
            yield return (a.ProgramFilesX86, TipoDeRaiz.Programas);
        }

        yield return (a.ProgramData, TipoDeRaiz.Programas);
        yield return (Path.Combine(a.AppDataLocal, "Programs"), TipoDeRaiz.Programas);
        yield return (a.AppDataRoaming, TipoDeRaiz.DadosDoUsuario);
        yield return (a.AppDataLocal, TipoDeRaiz.DadosDoUsuario);
        yield return (a.MenuIniciarComum, TipoDeRaiz.MenuIniciar);
        yield return (a.MenuIniciarUsuario, TipoDeRaiz.MenuIniciar);
    }

    // ================================================================ registro

    private static readonly (RaizRegistro Raiz, VisaoRegistro Visao, string Software)[] Origens =
    [
        (RaizRegistro.LocalMachine, VisaoRegistro.Visao64, "SOFTWARE"),
        (RaizRegistro.LocalMachine, VisaoRegistro.Visao32, "SOFTWARE"),
        (RaizRegistro.CurrentUser, VisaoRegistro.Visao64, "Software"),
    ];

    private const string CaminhoUninstall = @"Microsoft\Windows\CurrentVersion\Uninstall";
    private const string CaminhoAppPaths = @"Microsoft\Windows\CurrentVersion\App Paths";
    private const string CaminhoRun = @"Microsoft\Windows\CurrentVersion\Run";
    private const string CaminhoStartupApproved = @"Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    /// <summary>Junta os resultados do registro, sem repetir e sem aceitar chaves protegidas.</summary>
    private sealed class Coletor(ListaProtecao protecao, IRegistro registro)
    {
        private readonly HashSet<string> _vistos = new(StringComparer.OrdinalIgnoreCase);

        public List<Residuo> Itens { get; } = [];

        public void Chave(RaizRegistro raiz, VisaoRegistro visao, string caminho, SeloResiduo selo, string regra, string motivo)
        {
            if (protecao.EhChaveProtegida(raiz, visao, caminho) || !registro.ChaveExiste(raiz, visao, caminho))
            {
                return;
            }

            var chave = new ChaveRegistroRef(raiz, visao, caminho);
            if (_vistos.Add(chave.Exibicao))
            {
                Itens.Add(new Residuo(TipoResiduo.ChaveRegistro, chave.Exibicao, selo, regra, motivo, Chave: chave));
            }
        }

        public void Valor(RaizRegistro raiz, VisaoRegistro visao, string caminhoChave, string nomeValor, SeloResiduo selo, string motivo)
        {
            // Apagar um valor de Run não apaga a chave Run; só estas chaves aceitam isso.
            if (!ListaProtecao.PermiteApagarValor(raiz, visao, caminhoChave))
            {
                return;
            }

            var chave = new ChaveRegistroRef(raiz, visao, caminhoChave);
            var texto = $"{chave.Exibicao} [{nomeValor}]";
            if (_vistos.Add(texto))
            {
                Itens.Add(new Residuo(TipoResiduo.ValorRegistro, texto, selo, "R8", motivo, Chave: chave, NomeValor: nomeValor));
            }
        }
    }

    /// <summary>
    /// A "pasta do programa" só serve de referência (R2, R7, R8) se não for protegida, não for uma raiz de busca
    /// e não abrigar nem estiver dentro da pasta de outro programa. Senão R2/R8 marcariam coisas de outros programas.
    /// </summary>
    private string? PastaConfiavel(IdentidadePrograma id, ProgramaInstalado[] outros)
    {
        var pasta = id.PastaDoPrograma;
        if (pasta is null || _protecao.EhCaminhoProtegido(pasta) || RaizesDeBusca().Any(r => Igual(r.Caminho, pasta)))
        {
            return null;
        }

        foreach (var outro in outros)
        {
            var idOutro = new IdentidadePrograma(outro, _ambiente, _arquivos);
            var dele = idOutro.PastaDoPrograma ?? idOutro.InstallLocation;
            if (dele is not null && (Igual(dele, pasta) || Comandos.EstaDentro(dele, pasta) || Comandos.EstaDentro(pasta, dele)))
            {
                return null;
            }
        }

        return pasta;
    }

    private List<Residuo> VarrerRegistro(IdentidadePrograma id, ProgramaInstalado[] outros, CancellationToken ct)
    {
        var coletor = new Coletor(_protecao, _registro);

        // R1: a chave Uninstall do próprio programa.
        var (raizUn, visaoUn, softwareUn) = OrigemDoPrograma(id.Programa.Origem);
        coletor.Chave(raizUn, visaoUn, $@"{softwareUn}\{CaminhoUninstall}\{id.Programa.NomeChave}",
            SeloResiduo.Seguro, "R1", "Registro de desinstalação do programa");

        foreach (var (raiz, visao, software) in Origens)
        {
            ct.ThrowIfCancellationRequested();
            VarrerAppPaths(id, raiz, visao, software, coletor);
            VarrerSoftware(id, raiz, visao, software, coletor);
            VarrerInicializacao(id, raiz, visao, software, coletor);
        }

        return coletor.Itens;
    }

    /// <summary>R2.</summary>
    private void VarrerAppPaths(IdentidadePrograma id, RaizRegistro raiz, VisaoRegistro visao, string software, Coletor coletor)
    {
        if (id.PastaDoPrograma is null)
        {
            return;
        }

        var baseApp = $@"{software}\{CaminhoAppPaths}";
        foreach (var nome in _registro.Subchaves(raiz, visao, baseApp))
        {
            var caminho = $@"{baseApp}\{nome}";
            var padrao = _registro.Valores(raiz, visao, caminho).FirstOrDefault(v => v.Nome.Length == 0)?.Dado as string;
            var exe = Comandos.ExtrairExecutavel(padrao);
            if (!Comandos.EstaDentro(exe, id.PastaDoPrograma))
            {
                continue;
            }

            if (_arquivos.ArquivoExiste(exe!))
            {
                coletor.Chave(raiz, visao, caminho, SeloResiduo.Verificar, "R2", "Atalho de execução; o programa ainda existe no disco");
            }
            else
            {
                coletor.Chave(raiz, visao, caminho, SeloResiduo.Seguro, "R2", "Atalho de execução de um programa que não existe mais");
            }
        }
    }

    /// <summary>R3 a R7.</summary>
    private void VarrerSoftware(IdentidadePrograma id, RaizRegistro raiz, VisaoRegistro visao, string software, Coletor coletor)
    {
        foreach (var nome1 in _registro.Subchaves(raiz, visao, software))
        {
            var caminho1 = $@"{software}\{nome1}";
            if (_protecao.EhChaveProtegida(raiz, visao, caminho1))
            {
                continue;
            }

            var casamento = id.Casar(nome1);
            if (casamento == Casamento.Exato)
            {
                coletor.Chave(raiz, visao, caminho1, SeloResiduo.Provavel, "R4", "Configurações com o nome do programa");
                continue;
            }

            if (casamento == Casamento.Contem)
            {
                coletor.Chave(raiz, visao, caminho1, SeloResiduo.Verificar, "R6", "O nome da chave contém o nome do programa");
                continue;
            }

            if (id.EhEditor(nome1))
            {
                var filhos = _registro.Subchaves(raiz, visao, caminho1);
                var combinados = filhos.Where(f => id.Casar(f) == Casamento.Exato).ToArray();
                foreach (var filho in combinados)
                {
                    coletor.Chave(raiz, visao, $@"{caminho1}\{filho}", SeloResiduo.Provavel, "R3", "Configurações do programa dentro da chave do editor");
                }

                // R5: a chave do editor só se não restar nada além da chave do programa.
                if (casamento == Casamento.SoEditor && combinados.Length > 0 && combinados.Length == filhos.Count)
                {
                    coletor.Chave(raiz, visao, caminho1, SeloResiduo.Verificar, "R5", "Chave do editor; só havia o programa dentro dela");
                }

                continue;
            }

            // R7: valor que aponta para dentro da pasta do programa.
            if (id.PastaDoPrograma is not null
                && _registro.Valores(raiz, visao, caminho1).Any(v => v.Dado is string s && ApontaParaDentro(s, id.PastaDoPrograma)))
            {
                coletor.Chave(raiz, visao, caminho1, SeloResiduo.Verificar, "R7", "Tem valores que apontam para a pasta do programa");
            }
        }
    }

    /// <summary>R8: valores de inicialização automática (Run) e o StartupApproved correspondente.</summary>
    private void VarrerInicializacao(IdentidadePrograma id, RaizRegistro raiz, VisaoRegistro visao, string software, Coletor coletor)
    {
        if (id.PastaDoPrograma is null)
        {
            return;
        }

        var caminhoRun = $@"{software}\{CaminhoRun}";
        foreach (var valor in _registro.Valores(raiz, visao, caminhoRun))
        {
            if (valor.Dado is not string comando)
            {
                continue;
            }

            var exe = Comandos.ExtrairExecutavel(comando);
            if (!Comandos.EstaDentro(exe, id.PastaDoPrograma))
            {
                continue;
            }

            var existe = _arquivos.ArquivoExiste(exe!);
            var selo = existe ? SeloResiduo.Verificar : SeloResiduo.Provavel;
            var motivo = existe
                ? "Inicia com o Windows; o programa ainda existe no disco"
                : "Inicia com o Windows um programa que não existe mais";
            coletor.Valor(raiz, visao, caminhoRun, valor.Nome, selo, motivo);

            // O valor de mesmo nome em StartupApproved (liga/desliga do Gerenciador de Tarefas).
            // Programas de 32 bits do HKLM usam "Run32", na visão de 64 bits.
            var ehHklm32 = raiz == RaizRegistro.LocalMachine && visao == VisaoRegistro.Visao32;
            var visaoAprovada = ehHklm32 ? VisaoRegistro.Visao64 : visao;
            var caminhoAprovado = $@"{software}\{CaminhoStartupApproved}\{(ehHklm32 ? "Run32" : "Run")}";
            if (_registro.Valores(raiz, visaoAprovada, caminhoAprovado).Any(v => string.Equals(v.Nome, valor.Nome, StringComparison.OrdinalIgnoreCase)))
            {
                coletor.Valor(raiz, visaoAprovada, caminhoAprovado, valor.Nome, selo, motivo);
            }
        }
    }

    private static bool ApontaParaDentro(string valor, string pasta) =>
        valor.Contains(pasta.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase);

    private static (RaizRegistro, VisaoRegistro, string) OrigemDoPrograma(OrigemRegistro origem) => origem switch
    {
        OrigemRegistro.MaquinaPrograma64 => (RaizRegistro.LocalMachine, VisaoRegistro.Visao64, "SOFTWARE"),
        OrigemRegistro.MaquinaPrograma32 => (RaizRegistro.LocalMachine, VisaoRegistro.Visao32, "SOFTWARE"),
        _ => (RaizRegistro.CurrentUser, VisaoRegistro.Visao64, "Software"),
    };

    private static bool Igual(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}

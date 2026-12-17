using System.Diagnostics;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using KillPilot.Core.Protecao;
using KillPilot.Core.Seguranca;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Core.Quarentena;

public enum ResultadoTipo
{
    /// <summary>Feito.</summary>
    Ok,

    /// <summary>Modo simulação: nada foi alterado.</summary>
    Simulado,

    /// <summary>A lista de proteção (ou uma regra de segurança) impediu.</summary>
    Bloqueado,

    NaoEncontrado,

    /// <summary>Já existe algo no destino da restauração; nada foi sobrescrito.</summary>
    Conflito,

    /// <summary>O disco do item não está conectado agora. Não é erro.</summary>
    DiscoIndisponivel,

    Falhou,
}

public sealed record ResultadoOperacao(ResultadoTipo Tipo, string Mensagem, ItemQuarentena? Item = null)
{
    public bool Sucesso => Tipo is ResultadoTipo.Ok or ResultadoTipo.Simulado;
}

/// <summary>Onde ficam a quarentena, o manifesto e o log.</summary>
public sealed class OpcoesQuarentena
{
    /// <summary>Pasta de dados do app: manifesto, backups .reg e logs. Padrão: %ProgramData%\KillPilot.</summary>
    public string PastaDeDados { get; init; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KillPilot");

    /// <summary>Pasta da quarentena de cada volume, a partir da raiz dele. Tem de ficar NO MESMO volume.</summary>
    public Func<string, string> PastaDaQuarentenaNoVolume { get; init; } = raiz => Path.Combine(raiz, ".KillPilotQuarentena");

    /// <summary>Oculta + sistema + ACL só para Administradores e SYSTEM. Só os testes desligam.</summary>
    public bool ProtegerPastaDaQuarentena { get; init; } = true;

    public string ArquivoDoManifesto => Path.Combine(PastaDeDados, "quarentena.json");

    public string PastaDosBackupsReg => Path.Combine(PastaDeDados, "registro");

    public string PastaDosLogs => Path.Combine(PastaDeDados, "logs");
}

/// <summary>
/// A ÚNICA classe do app que apaga ou move arquivos, pastas, chaves e valores de registro do usuário
/// (regra de segurança 1). Todo o resto do código só LÊ.
///
/// Nada é apagado direto: pastas vão para a quarentena do volume (mover dentro do mesmo disco, sem
/// copiar); chaves são exportadas para .reg antes; valores têm nome, tipo e dado gravados no manifesto.
/// Tudo passa antes pela <see cref="ListaProtecao"/>. No modo simulação nada é alterado.
/// </summary>
public sealed partial class OperacoesDestrutivas(
    ListaProtecao protecao,
    GerenciadorManifesto manifesto,
    LogDeOperacoes log,
    OpcoesQuarentena opcoes,
    IExecutorDestrutivo executor,
    bool simulacao = true)
{
    private static readonly TimeSpan TempoLimiteRegExe = TimeSpan.FromSeconds(60);

    /// <summary>Cria com os caminhos padrão e o executor REAL. O modo simulação começa LIGADO.</summary>
    public static OperacoesDestrutivas Criar(bool simulacao = true)
    {
        var opcoes = new OpcoesQuarentena();
        return ComExecutorReal(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs),
            opcoes,
            simulacao);
    }

    /// <summary>Com o executor real (o único código que de fato altera disco e registro).</summary>
    /// <remarks>
    /// <see cref="TravaDeSeguranca"/>: fora do Sandbox, a simulação não desliga. Única exceção: <paramref name="escopoDeTeste"/>,
    /// que limita a operação a pastas %TEMP%\KillPilotTeste-* e a chaves cujo último nome começa com "KillPilotTeste"
    /// (PoC <c>--poc</c> e testes do executor); nunca vale para programas reais.
    /// </remarks>
    public static OperacoesDestrutivas ComExecutorReal(
        ListaProtecao protecao, GerenciadorManifesto manifesto, LogDeOperacoes log, OpcoesQuarentena opcoes, bool simulacao = true) =>
        Montar(protecao, manifesto, log, opcoes, simulacao, escopoDeTeste: false);

    /// <summary>
    /// INTERNAL de propósito (visível só para os testes e para o <c>--poc</c> do app, ver InternalsVisibleTo): a interface nunca
    /// consegue pedir o escopo de teste. Só age em %TEMP%\KillPilotTeste-* e em chaves/valores "KillPilotTeste*".
    /// </summary>
    internal static OperacoesDestrutivas ComExecutorRealEmEscopoDeTeste(
        ListaProtecao protecao, GerenciadorManifesto manifesto, LogDeOperacoes log, OpcoesQuarentena opcoes, bool simulacao = false) =>
        Montar(protecao, manifesto, log, opcoes, simulacao, escopoDeTeste: true);

    private static OperacoesDestrutivas Montar(
        ListaProtecao protecao, GerenciadorManifesto manifesto, LogDeOperacoes log, OpcoesQuarentena opcoes, bool simulacao, bool escopoDeTeste)
    {
        var efetiva = TravaDeSeguranca.SimulacaoEfetiva(simulacao, DeteccaoDeSandbox.EstaNoSandbox(), escopoDeTeste);
        var operacoes = new OperacoesDestrutivas(protecao, manifesto, log, opcoes, new ExecutorReal(), efetiva)
        {
            SimulacaoForcadaPelaTrava = efetiva && !simulacao,
            EscopoDeTeste = escopoDeTeste,
        };
        if (operacoes.SimulacaoForcadaPelaTrava)
        {
            log.Aviso(TravaDeSeguranca.Mensagem);
        }

        return operacoes;
    }

    public bool Simulacao { get; } = simulacao;

    /// <summary>Pediram para desligar a simulação, mas a trava a manteve ligada (a interface mostra o aviso).</summary>
    public bool SimulacaoForcadaPelaTrava { get; init; }

    /// <summary>Limita as operações a %TEMP% e a chaves "KillPilotTeste*".</summary>
    public bool EscopoDeTeste { get; init; }

    private static bool PastaForaDoEscopoDeTeste(string completo)
    {
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + @"\";
        if (!completo.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Só dentro de uma pasta KillPilotTeste-* (nunca o %TEMP% inteiro).
        var primeiro = completo[temp.Length..].Split('\\')[0];
        return !primeiro.StartsWith("KillPilotTeste-", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ChaveForaDoEscopoDeTeste(string caminho) =>
        !Path.GetFileName(caminho.TrimEnd('\\')).StartsWith("KillPilotTeste", StringComparison.OrdinalIgnoreCase);

    // ================================================================ pastas

    public ResultadoOperacao MoverPastaParaQuarentena(string caminho, string programa, string regra, long? tamanhoBytes = null)
    {
        string completo;
        try
        {
            completo = Path.TrimEndingDirectorySeparator(Path.GetFullPath(caminho));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Registrar(ResultadoTipo.Falhou, $"Caminho inválido: '{caminho}'");
        }

        if (protecao.EhCaminhoProtegido(completo))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Protegido pela lista de proteção: {completo}");
        }

        if (!Directory.Exists(completo))
        {
            return Registrar(ResultadoTipo.NaoEncontrado, $"Pasta não encontrada: {completo}");
        }

        if (EscopoDeTeste && PastaForaDoEscopoDeTeste(completo))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Fora do escopo de teste (só %TEMP%\\KillPilotTeste-*): {completo}");
        }

        if (TemAncestralLink(completo))
        {
            return Registrar(ResultadoTipo.Falhou, $"Uma pasta acima é um link ou junção, não será movida: {completo}");
        }

        var info = new DirectoryInfo(completo);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return Registrar(ResultadoTipo.Falhou, $"É um link ou junção, não será movida: {completo}");
        }

        var raiz = Volumes.RaizDoCaminho(completo);
        var volumeId = Volumes.IdDoVolume(completo);
        if (raiz is null || volumeId is null)
        {
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível identificar o disco de {completo}");
        }

        var pastaQuarentena = opcoes.PastaDaQuarentenaNoVolume(raiz);
        var erroDeVolume = ExigirQuarentenaNoMesmoVolume(pastaQuarentena, raiz, volumeId);
        if (erroDeVolume is not null)
        {
            // Mover entre volumes é copiar + apagar sem controle. Sem quarentena própria no volume do item: recusa.
            return Registrar(ResultadoTipo.Falhou, $"{erroDeVolume} ({completo})");
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: moveria para a quarentena a pasta {completo}");
        }

        if (PrepararPastaDeDados() is { } falhaDados)
        {
            return falhaDados;
        }

        var id = Guid.NewGuid();
        var pastaDoItem = Path.Combine(pastaQuarentena, id.ToString("N"));
        var destino = Path.Combine(pastaDoItem, info.Name);
        var item = new ItemQuarentena
        {
            Id = id,
            Programa = programa,
            Regra = regra,
            Tipo = TipoItem.Pasta,
            Estado = EstadoItem.EmAndamento,
            DataUtc = DateTime.UtcNow,
            TamanhoBytes = tamanhoBytes,
            CaminhoOriginal = completo,
            VolumeId = volumeId,
            CaminhoNaQuarentena = Path.GetRelativePath(raiz, destino),
        };

        try
        {
            PrepararPastaDaQuarentena(pastaQuarentena);
            manifesto.Gravar(item); // antes de mexer: se o app cair, o manifesto sabe
            executor.CriarPasta(pastaDoItem);
            executor.MoverPasta(completo, destino);
            item.Estado = EstadoItem.EmQuarentena;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ErroDeDisco(ex))
        {
            DesfazerMovimento(completo, destino, pastaDoItem);
            manifesto.Esquecer(id);
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível mover {completo}: {ex.Message}");
        }

        return Registrar(ResultadoTipo.Ok, $"Movida para a quarentena: {completo}", item);
    }

    // ================================================================ chaves de registro

    public ResultadoOperacao ApagarChaveParaQuarentena(ChaveRegistroRef chave, string programa, string regra)
    {
        var logico = ListaProtecao.CaminhoLogico(chave.Raiz, chave.Visao, chave.Caminho);
        if (logico is null || protecao.EhChaveProtegida(chave.Raiz, chave.Visao, chave.Caminho))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Chave protegida pela lista de proteção: {chave.Caminho}");
        }

        if (EscopoDeTeste && ChaveForaDoEscopoDeTeste(chave.Caminho))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Fora do escopo de teste (só chaves KillPilotTeste*): {chave.Caminho}");
        }

        using var baseKey = AbrirBase(chave.Raiz, chave.Visao);
        using (var existente = baseKey.OpenSubKey(chave.Caminho, writable: false))
        {
            if (existente is null)
            {
                return Registrar(ResultadoTipo.NaoEncontrado, $"Chave não encontrada: {logico}");
            }
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: exportaria e apagaria a chave {logico}");
        }

        if (PrepararPastaDeDados() is { } falhaDados)
        {
            return falhaDados;
        }

        var id = Guid.NewGuid();
        var arquivoReg = Path.Combine(opcoes.PastaDosBackupsReg, id.ToString("N") + ".reg");
        var apagando = false;
        var item = new ItemQuarentena
        {
            Id = id,
            Programa = programa,
            Regra = regra,
            Tipo = TipoItem.ChaveRegistro,
            Estado = EstadoItem.EmAndamento,
            DataUtc = DateTime.UtcNow,
            Raiz = chave.Raiz,
            Visao = chave.Visao,
            CaminhoChave = chave.Caminho,
            ArquivoReg = arquivoReg,
        };

        try
        {
            executor.CriarPasta(opcoes.PastaDosBackupsReg);
            var exportacao = executor.ExportarChave(NomeParaRegExe(chave), arquivoReg, chave.Visao);
            if (exportacao.Codigo != 0 || !File.Exists(arquivoReg) || new FileInfo(arquivoReg).Length == 0)
            {
                // Sem backup, não apaga.
                return Registrar(ResultadoTipo.Falhou, $"Não foi possível exportar {logico} (reg.exe: {exportacao.Saida.Trim()})");
            }

            if (!RegSoContem(arquivoReg, chave.Raiz, chave.Caminho))
            {
                return Registrar(ResultadoTipo.Falhou, $"O backup exportado de {logico} está incompleto; a chave não será apagada.");
            }

            manifesto.Gravar(item);
            apagando = true;
            executor.ApagarArvoreDeChave(chave.Raiz, chave.Visao, chave.Caminho);
            item.Estado = EstadoItem.EmQuarentena;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Pode ter apagado só uma parte da árvore: recoloca tudo a partir do backup antes de desistir.
            if (apagando)
            {
                TentarReimportar(chave, arquivoReg);
            }

            MelhorEsforco(() => manifesto.Esquecer(id));
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível apagar {logico}: {ex.Message}");
        }

        return Registrar(ResultadoTipo.Ok, $"Chave exportada para {arquivoReg} e apagada: {logico}", item);
    }

    // ================================================================ valores de registro (Run)

    public ResultadoOperacao ApagarValorParaQuarentena(ChaveRegistroRef chave, string nomeValor, string programa, string regra)
    {
        var logico = ListaProtecao.CaminhoLogico(chave.Raiz, chave.Visao, chave.Caminho);
        if (logico is null || !ListaProtecao.PermiteApagarValor(chave.Raiz, chave.Visao, chave.Caminho))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Valores desta chave não podem ser apagados: {chave.Caminho}");
        }

        if (EscopoDeTeste && !nomeValor.StartsWith("KillPilotTeste", StringComparison.OrdinalIgnoreCase))
        {
            return Registrar(ResultadoTipo.Bloqueado, "Fora do escopo de teste (só valores KillPilotTeste*)");
        }

        using var baseKey = AbrirBase(chave.Raiz, chave.Visao);
        using var aberta = baseKey.OpenSubKey(chave.Caminho, writable: false);
        if (aberta is null || !aberta.GetValueNames().Contains(nomeValor, StringComparer.OrdinalIgnoreCase))
        {
            return Registrar(ResultadoTipo.NaoEncontrado, $"Valor não encontrado: {logico} [{nomeValor}]");
        }

        var tipo = aberta.GetValueKind(nomeValor);
        var dado = aberta.GetValue(nomeValor, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        var serial = SerializadorDeValor.Serializar(tipo, dado);
        if (serial is null)
        {
            return Registrar(ResultadoTipo.Falhou, $"Tipo de valor sem suporte para restauração ({tipo}): {logico} [{nomeValor}]");
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: guardaria e apagaria o valor {logico} [{nomeValor}]");
        }

        if (PrepararPastaDeDados() is { } falhaDados)
        {
            return falhaDados;
        }

        var item = new ItemQuarentena
        {
            Id = Guid.NewGuid(),
            Programa = programa,
            Regra = regra,
            Tipo = TipoItem.ValorRegistro,
            Estado = EstadoItem.EmAndamento,
            DataUtc = DateTime.UtcNow,
            Raiz = chave.Raiz,
            Visao = chave.Visao,
            CaminhoChave = chave.Caminho,
            NomeValor = nomeValor,
            TipoValor = serial.Value.Tipo,
            DadoValor = serial.Value.Dado,
        };

        var apagou = false;
        try
        {
            manifesto.Gravar(item);
            executor.ApagarValor(chave.Raiz, chave.Visao, chave.Caminho, nomeValor);
            apagou = true;
            item.Estado = EstadoItem.EmQuarentena;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ErroDeDisco(ex))
        {
            if (!apagou)
            {
                MelhorEsforco(() => manifesto.Esquecer(item.Id));
            }

            // Se o valor JÁ foi apagado, o item fica no manifesto (EmAndamento, com o dado) para a reconciliação não perdê-lo.
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível concluir o apagamento do valor {logico} [{nomeValor}]: {ex.Message}");
        }

        return Registrar(ResultadoTipo.Ok, $"Valor guardado no manifesto e apagado: {logico} [{nomeValor}]", item);
    }

    // ================================================================ restaurar

    /// <summary>Restaura UM item. Nunca sobrescreve: se o destino já existe, devolve <see cref="ResultadoTipo.Conflito"/>.</summary>
    public ResultadoOperacao Restaurar(Guid id)
    {
        var item = manifesto.Obter(id);
        if (item is null)
        {
            return Registrar(ResultadoTipo.NaoEncontrado, $"Item {id:N} não está no manifesto.");
        }

        if (item.Estado != EstadoItem.EmQuarentena)
        {
            return Registrar(ResultadoTipo.Falhou, $"O item não está em quarentena (estado: {item.Estado}).", item);
        }

        return item.Tipo switch
        {
            TipoItem.Pasta => RestaurarPasta(item),
            TipoItem.ChaveRegistro => RestaurarChave(item),
            _ => RestaurarValor(item),
        };
    }

    /// <summary>True se o disco do item não está conectado agora (para mostrar "Disco indisponível").</summary>
    public static bool DiscoIndisponivel(ItemQuarentena item) =>
        item.Tipo == TipoItem.Pasta && item.VolumeId is not null && Volumes.RaizDoVolume(item.VolumeId) is null;

    private ResultadoOperacao RestaurarPasta(ItemQuarentena item)
    {
        if (item.VolumeId is null || item.CaminhoOriginal is null || item.CaminhoNaQuarentena is null)
        {
            return Registrar(ResultadoTipo.Falhou, "Manifesto incompleto para este item.", item);
        }

        var raiz = Volumes.RaizDoVolume(item.VolumeId);
        if (raiz is null)
        {
            return Registrar(ResultadoTipo.DiscoIndisponivel, $"Disco indisponível: {item.CaminhoOriginal}", item);
        }

        // A letra pode ter mudado: reconstrói o destino na raiz ATUAL do volume.
        var original = Path.GetFullPath(item.CaminhoOriginal);
        var semRaiz = original[(Path.GetPathRoot(original)?.Length ?? 0)..];
        var destino = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(raiz, semRaiz)));
        var pastaQuarentena = Path.TrimEndingDirectorySeparator(Path.GetFullPath(opcoes.PastaDaQuarentenaNoVolume(raiz)));
        var origem = Path.GetFullPath(Path.Combine(raiz, item.CaminhoNaQuarentena));

        // Um manifesto adulterado não pode apontar para fora da quarentena nem para um destino protegido.
        if (!origem.StartsWith(pastaQuarentena + @"\", StringComparison.OrdinalIgnoreCase))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Caminho de quarentena fora da pasta da quarentena: {origem}", item);
        }

        if (protecao.EhCaminhoProtegido(destino))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"O destino da restauração é protegido: {destino}", item);
        }

        if (!Directory.Exists(origem))
        {
            return Registrar(ResultadoTipo.NaoEncontrado, $"A pasta não está mais na quarentena: {origem}", item);
        }

        if (Directory.Exists(destino) || File.Exists(destino))
        {
            return Registrar(ResultadoTipo.Conflito, $"Já existe algo em {destino}; nada foi sobrescrito.", item);
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: restauraria {destino}", item);
        }

        try
        {
            executor.CriarPasta(Path.GetDirectoryName(destino)!);
            executor.MoverPasta(origem, destino);
            item.Estado = EstadoItem.Restaurado;
            MelhorEsforco(() => manifesto.Gravar(item)); // se falhar, a reconciliação percebe que a pasta já voltou
            MelhorEsforco(() => executor.ApagarPastaSeVazia(Path.GetDirectoryName(origem)));
        }
        catch (Exception ex) when (ErroDeDisco(ex))
        {
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível restaurar {destino}: {ex.Message}", item);
        }

        return Registrar(ResultadoTipo.Ok, $"Restaurada: {destino}", item);
    }

    private ResultadoOperacao RestaurarChave(ItemQuarentena item)
    {
        if (item.Raiz is not { } raiz || item.Visao is not { } visao || item.CaminhoChave is null || item.ArquivoReg is null)
        {
            return Registrar(ResultadoTipo.Falhou, "Manifesto incompleto para este item.", item);
        }

        var chave = new ChaveRegistroRef(raiz, visao, item.CaminhoChave);
        if (protecao.EhChaveProtegida(raiz, visao, item.CaminhoChave))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"A chave a restaurar é protegida: {chave.Exibicao}", item);
        }

        var pastaDosBackups = Path.TrimEndingDirectorySeparator(Path.GetFullPath(opcoes.PastaDosBackupsReg));
        if (!Path.GetFullPath(item.ArquivoReg).StartsWith(pastaDosBackups + @"\", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Path.GetExtension(item.ArquivoReg), ".reg", StringComparison.OrdinalIgnoreCase))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"O backup .reg está fora da pasta de backups: {item.ArquivoReg}", item);
        }

        if (!File.Exists(item.ArquivoReg))
        {
            return Registrar(ResultadoTipo.NaoEncontrado, $"Backup .reg não encontrado: {item.ArquivoReg}", item);
        }

        using var baseKey = AbrirBase(raiz, visao);
        using (var existente = baseKey.OpenSubKey(item.CaminhoChave, writable: false))
        {
            if (existente is not null)
            {
                return Registrar(ResultadoTipo.Conflito, $"A chave já existe: {chave.Exibicao}; nada foi sobrescrito.", item);
            }
        }

        if (!RegSoContem(item.ArquivoReg, raiz, item.CaminhoChave))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"O backup .reg tem chaves além de {chave.Exibicao}; não será importado.", item);
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: restauraria a chave {chave.Exibicao}", item);
        }

        var importacao = executor.ImportarChave(item.ArquivoReg, visao);
        using var depois = baseKey.OpenSubKey(item.CaminhoChave, writable: false);
        if (importacao.Codigo != 0 || depois is null)
        {
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível importar {item.ArquivoReg} (reg.exe: {importacao.Saida.Trim()})", item);
        }

        item.Estado = EstadoItem.Restaurado;
        manifesto.Gravar(item);
        return Registrar(ResultadoTipo.Ok, $"Chave restaurada: {chave.Exibicao}", item);
    }

    private ResultadoOperacao RestaurarValor(ItemQuarentena item)
    {
        if (item.Raiz is not { } raiz || item.Visao is not { } visao || item.CaminhoChave is null || item.NomeValor is null)
        {
            return Registrar(ResultadoTipo.Falhou, "Manifesto incompleto para este item.", item);
        }

        var chave = new ChaveRegistroRef(raiz, visao, item.CaminhoChave);
        if (!ListaProtecao.PermiteApagarValor(raiz, visao, item.CaminhoChave))
        {
            return Registrar(ResultadoTipo.Bloqueado, $"Valores desta chave não são restaurados pelo app: {chave.Exibicao}", item);
        }

        var valor = SerializadorDeValor.Desserializar(item.TipoValor, item.DadoValor);
        if (valor is null)
        {
            return Registrar(ResultadoTipo.Falhou, "O valor guardado no manifesto está ilegível.", item);
        }

        using var baseKey = AbrirBase(raiz, visao);
        using var chaveAberta = baseKey.OpenSubKey(item.CaminhoChave, writable: false);
        if (chaveAberta?.GetValueNames().Contains(item.NomeValor, StringComparer.OrdinalIgnoreCase) == true)
        {
            return Registrar(ResultadoTipo.Conflito, $"O valor já existe: {chave.Exibicao} [{item.NomeValor}]; nada foi sobrescrito.", item);
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: recriaria o valor {chave.Exibicao} [{item.NomeValor}]", item);
        }

        try
        {
            // Recria SÓ este valor, pela API. Os outros valores da chave não são tocados.
            executor.DefinirValor(raiz, visao, item.CaminhoChave, item.NomeValor, valor.Value.Dado, valor.Value.Tipo);
            item.Estado = EstadoItem.Restaurado;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível recriar o valor: {ex.Message}", item);
        }

        return Registrar(ResultadoTipo.Ok, $"Valor restaurado: {chave.Exibicao} [{item.NomeValor}]", item);
    }

    // ================================================================ apagar definitivamente

    /// <summary>Apaga de vez um item que está na quarentena (não dá para desfazer). Usado pelo Histórico.</summary>
    public ResultadoOperacao ApagarDefinitivamente(Guid id)
    {
        var item = manifesto.Obter(id);
        if (item is null || item.Estado != EstadoItem.EmQuarentena)
        {
            return Registrar(ResultadoTipo.NaoEncontrado, $"Item {id:N} não está em quarentena.", item);
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: apagaria definitivamente {item.Descricao}", item);
        }

        try
        {
            switch (item.Tipo)
            {
                case TipoItem.Pasta:
                    var raiz = item.VolumeId is null ? null : Volumes.RaizDoVolume(item.VolumeId);
                    if (raiz is null || item.CaminhoNaQuarentena is null)
                    {
                        return Registrar(ResultadoTipo.DiscoIndisponivel, $"Disco indisponível: {item.CaminhoOriginal}", item);
                    }

                    var pastaDoItem = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(raiz, item.CaminhoNaQuarentena)))!;
                    var pastaQuarentena = Path.TrimEndingDirectorySeparator(Path.GetFullPath(opcoes.PastaDaQuarentenaNoVolume(raiz)));
                    if (!pastaDoItem.StartsWith(pastaQuarentena + @"\", StringComparison.OrdinalIgnoreCase))
                    {
                        return Registrar(ResultadoTipo.Bloqueado, $"Caminho fora da pasta da quarentena: {pastaDoItem}", item);
                    }

                    if (Directory.Exists(pastaDoItem))
                    {
                        executor.ApagarPastaRecursiva(pastaDoItem);
                    }

                    break;

                case TipoItem.ChaveRegistro:
                    if (item.ArquivoReg is not null
                        && Path.GetFullPath(item.ArquivoReg).StartsWith(Path.GetFullPath(opcoes.PastaDosBackupsReg) + @"\", StringComparison.OrdinalIgnoreCase))
                    {
                        executor.ApagarArquivo(item.ArquivoReg);
                    }

                    break;
            }

            item.Estado = EstadoItem.ApagadoDefinitivamente;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ErroDeDisco(ex))
        {
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível apagar definitivamente: {ex.Message}", item);
        }

        return Registrar(ResultadoTipo.Ok, $"Apagado definitivamente: {item.Descricao}", item);
    }

    // ================================================================ apoio

    private ResultadoOperacao Registrar(ResultadoTipo tipo, string mensagem, ItemQuarentena? item = null)
    {
        switch (tipo)
        {
            case ResultadoTipo.Ok or ResultadoTipo.Simulado:
                log.Info(mensagem);
                break;
            case ResultadoTipo.Falhou:
                log.Erro(mensagem);
                break;
            default:
                log.Aviso(mensagem);
                break;
        }

        return new ResultadoOperacao(tipo, mensagem, item);
    }

    private static RegistryKey AbrirBase(RaizRegistro raiz, VisaoRegistro visao) =>
        RegistryKey.OpenBaseKey(
            raiz == RaizRegistro.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
            visao == VisaoRegistro.Visao32 ? RegistryView.Registry32 : RegistryView.Registry64);

    /// <summary>Nome da chave para o reg.exe: usa a visão (/reg:32 ou /reg:64), então não leva WOW6432Node.</summary>
    private static string NomeParaRegExe(ChaveRegistroRef chave) =>
        $@"{(chave.Raiz == RaizRegistro.LocalMachine ? "HKLM" : "HKCU")}\{chave.Caminho}";

    private static string VisaoParaRegExe(VisaoRegistro visao) => visao == VisaoRegistro.Visao32 ? "/reg:32" : "/reg:64";

    private void TentarReimportar(ChaveRegistroRef chave, string arquivoReg)
    {
        try
        {
            if (File.Exists(arquivoReg))
            {
                executor.ImportarChave(arquivoReg, chave.Visao);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            log.Erro($"Também não foi possível recolocar a chave a partir de {arquivoReg}: {ex.Message}");
        }
    }

    /// <summary>
    /// Cria a pasta da quarentena JÁ protegida (oculta, de sistema, só Administradores e SYSTEM). Se ela já
    /// existe, recusa quando é link/junção ou quando o dono não é Administradores/SYSTEM (alguém a criou antes).
    /// </summary>
    private void PrepararPastaDaQuarentena(string pasta)
    {
        if (!Directory.Exists(pasta))
        {
            executor.CriarPastaDaQuarentena(pasta, opcoes.ProtegerPastaDaQuarentena);
            return;
        }

        var info = new DirectoryInfo(pasta);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException("A pasta da quarentena é um link ou junção.");
        }

        if (opcoes.ProtegerPastaDaQuarentena && !DonoEhConfiavel(info))
        {
            throw new IOException("A pasta da quarentena existe, mas o dono dela não é Administradores/SYSTEM.");
        }
    }

    /// <summary>
    /// Achado 9: a quarentena do volume tem de estar MESMO no volume do item. Recusa se ela (ou uma pasta acima,
    /// até a raiz) for link/junção, ou se o volume real dela for outro. Devolve a mensagem de erro, ou null se está certo.
    /// </summary>
    private static string? ExigirQuarentenaNoMesmoVolume(string pastaQuarentena, string raiz, string volumeId)
    {
        var atual = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pastaQuarentena));
        while (atual is not null && !string.Equals(atual + @"\", raiz, StringComparison.OrdinalIgnoreCase)
               && !string.Equals(atual, Path.TrimEndingDirectorySeparator(raiz), StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(atual) && new DirectoryInfo(atual).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return "A pasta da quarentena passa por um link ou junção; ela precisa ficar no mesmo disco do item";
            }

            atual = Path.GetDirectoryName(atual);
        }

        var raizDaQuarentena = Volumes.RaizDoCaminho(pastaQuarentena);
        return raizDaQuarentena is null
            || !string.Equals(Volumes.IdDoVolume(pastaQuarentena), volumeId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(raizDaQuarentena, raiz, StringComparison.OrdinalIgnoreCase)
            ? "A quarentena precisa ficar no mesmo disco do item"
            : null;
    }

    /// <summary>
    /// Garante a pasta de dados (manifesto, .reg, logs) só para Administradores e SYSTEM. Se já existir com outro dono
    /// ou for link, recusa; se existir com dono certo, reaplica o ACL (ela pode ter sido criada herdando o de ProgramData).
    /// Devolve o resultado de falha, ou null se está tudo certo.
    /// </summary>
    private ResultadoOperacao? PrepararPastaDeDados()
    {
        try
        {
            var pasta = opcoes.PastaDeDados;
            if (Directory.Exists(pasta))
            {
                var info = new DirectoryInfo(pasta);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    return Registrar(ResultadoTipo.Falhou, $"A pasta de dados é um link ou junção: {pasta}");
                }

                if (opcoes.ProtegerPastaDaQuarentena && !DonoEhConfiavel(info))
                {
                    return Registrar(ResultadoTipo.Falhou, $"A pasta de dados existe, mas o dono dela não é Administradores/SYSTEM: {pasta}");
                }
            }

            if (opcoes.ProtegerPastaDaQuarentena)
            {
                executor.ProtegerPastaDeDados(pasta);
            }

            return null;
        }
        catch (Exception ex) when (ErroDeDisco(ex))
        {
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível proteger a pasta de dados: {ex.Message}");
        }
    }

    private static bool DonoEhConfiavel(DirectoryInfo pasta)
    {
        var dono = pasta.GetAccessControl().GetOwner(typeof(System.Security.Principal.SecurityIdentifier)) as System.Security.Principal.SecurityIdentifier;
        return dono is not null
            && (dono.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid)
                || dono.IsWellKnown(System.Security.Principal.WellKnownSidType.LocalSystemSid));
    }

    private static bool ErroDeDisco(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or SecurityException or InvalidDataException or System.Text.Json.JsonException;

    /// <summary>Limpezas e anotações que não podem invalidar um sucesso já alcançado.</summary>
    private void MelhorEsforco(Action acao)
    {
        try
        {
            acao();
        }
        catch (Exception ex) when (ErroDeDisco(ex))
        {
            log.Aviso($"Passo secundário não concluído (será reconciliado): {ex.Message}");
        }
    }

    /// <summary>True se algum diretório ACIMA do caminho é link ou junção (o Move mexeria em outro lugar).</summary>
    private static bool TemAncestralLink(string caminho)
    {
        var pai = Path.GetDirectoryName(caminho);
        while (pai is not null && Path.GetDirectoryName(pai) is not null)
        {
            if (Directory.Exists(pai) && new DirectoryInfo(pai).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return true;
            }

            pai = Path.GetDirectoryName(pai);
        }

        return false;
    }

    /// <summary>
    /// Confere que um .reg só mexe na chave esperada: todo cabeçalho [HKEY_...] tem de ser a própria chave ou
    /// uma filha, e não pode haver linha de exclusão ([-HKEY_...]). "WOW6432Node" é ignorado na comparação
    /// (o reg.exe pode ou não escrevê-lo conforme a visão).
    /// </summary>
    private static bool RegSoContem(string arquivo, RaizRegistro raiz, string caminho)
    {
        try
        {
            var prefixo = (raiz == RaizRegistro.LocalMachine ? @"HKEY_LOCAL_MACHINE\" : @"HKEY_CURRENT_USER\")
                + caminho.Replace(@"WOW6432Node\", string.Empty, StringComparison.OrdinalIgnoreCase);
            var achouAChave = false;
            foreach (var linha in File.ReadLines(arquivo))
            {
                var l = linha.Trim();
                if (l.StartsWith("[-", StringComparison.Ordinal))
                {
                    return false;
                }

                if (l.StartsWith("[HKEY_", StringComparison.OrdinalIgnoreCase) && l.EndsWith(']'))
                {
                    var cabecalho = l[1..^1].Replace(@"WOW6432Node\", string.Empty, StringComparison.OrdinalIgnoreCase);
                    if (!(cabecalho.Equals(prefixo, StringComparison.OrdinalIgnoreCase)
                        || cabecalho.StartsWith(prefixo + @"\", StringComparison.OrdinalIgnoreCase)))
                    {
                        return false;
                    }

                    achouAChave = true;
                }
            }

            return achouAChave;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Ao iniciar o app: acerta itens que ficaram a meio caminho (o app caiu, o manifesto não foi gravado).
    /// Só mexe no MANIFESTO (nunca em arquivos do usuário). Não faz nada em modo simulação. Devolve quantos itens acertou.
    /// </summary>
    public int ReconciliarPendentes()
    {
        if (Simulacao)
        {
            return 0;
        }

        var acertados = 0;
        foreach (var item in manifesto.Itens().ToList())
        {
            try
            {
                if (Reconciliar(item))
                {
                    acertados++;
                }
            }
            catch (Exception ex) when (ErroDeDisco(ex))
            {
                log.Aviso($"Não foi possível reconciliar o item {item.Id:N}: {ex.Message}");
            }
        }

        return acertados;
    }

    private bool Reconciliar(ItemQuarentena item)
    {
        switch (item.Tipo)
        {
            case TipoItem.Pasta when item.VolumeId is not null && item.CaminhoNaQuarentena is not null && item.CaminhoOriginal is not null:
                var raiz = Volumes.RaizDoVolume(item.VolumeId);
                if (raiz is null)
                {
                    return false; // disco ausente: nada a concluir agora
                }

                var naQuarentena = Directory.Exists(Path.Combine(raiz, item.CaminhoNaQuarentena));
                var noOriginal = Directory.Exists(item.CaminhoOriginal);
                if (item.Estado == EstadoItem.EmAndamento)
                {
                    if (naQuarentena && !noOriginal)
                    {
                        return Mudar(item, EstadoItem.EmQuarentena, "o movimento tinha terminado");
                    }

                    if (!naQuarentena && noOriginal)
                    {
                        manifesto.Esquecer(item.Id);
                        log.Info($"Reconciliação: o movimento de {item.CaminhoOriginal} nunca aconteceu; item descartado.");
                        return true;
                    }
                }
                else if (item.Estado == EstadoItem.EmQuarentena && !naQuarentena && noOriginal)
                {
                    return Mudar(item, EstadoItem.Restaurado, "a pasta já tinha voltado");
                }

                return false;

            case TipoItem.ChaveRegistro when item.Estado == EstadoItem.EmAndamento && item.Raiz is { } r && item.Visao is { } v && item.CaminhoChave is not null:
                using (var baseKey = AbrirBase(r, v))
                using (var existente = baseKey.OpenSubKey(item.CaminhoChave, writable: false))
                {
                    if (existente is not null)
                    {
                        manifesto.Esquecer(item.Id);
                        log.Info($"Reconciliação: a chave {item.Descricao} nunca foi apagada; item descartado.");
                        return true;
                    }
                }

                return item.ArquivoReg is not null && File.Exists(item.ArquivoReg) && Mudar(item, EstadoItem.EmQuarentena, "a chave já tinha sido apagada");

            case TipoItem.ValorRegistro when item.Estado == EstadoItem.EmAndamento && item.Raiz is { } r2 && item.Visao is { } v2 && item.CaminhoChave is not null && item.NomeValor is not null:
                using (var baseKey = AbrirBase(r2, v2))
                using (var chaveAberta = baseKey.OpenSubKey(item.CaminhoChave, writable: false))
                {
                    if (chaveAberta?.GetValueNames().Contains(item.NomeValor, StringComparer.OrdinalIgnoreCase) == true)
                    {
                        manifesto.Esquecer(item.Id);
                        log.Info($"Reconciliação: o valor {item.Descricao} nunca foi apagado; item descartado.");
                        return true;
                    }
                }

                return Mudar(item, EstadoItem.EmQuarentena, "o valor já tinha sido apagado");
        }

        return false;
    }

    private bool Mudar(ItemQuarentena item, EstadoItem novo, string motivo)
    {
        item.Estado = novo;
        manifesto.Gravar(item);
        log.Info($"Reconciliação: {item.Descricao} agora está {novo} ({motivo}).");
        return true;
    }


    /// <summary>Depois de uma falha: se a pasta já foi movida, devolve; limpa a pasta vazia do item.</summary>
    private void DesfazerMovimento(string original, string destino, string pastaDoItem)
    {
        try
        {
            if (Directory.Exists(destino) && !Directory.Exists(original))
            {
                executor.MoverPasta(destino, original);
            }

            executor.ApagarPastaSeVazia(pastaDoItem);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Erro($"Não foi possível desfazer o movimento de {original}: {ex.Message}");
        }
    }
}

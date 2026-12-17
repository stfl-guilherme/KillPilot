using System.Diagnostics;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using KillPilot.Core.Protecao;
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
public sealed class OperacoesDestrutivas(
    ListaProtecao protecao,
    GerenciadorManifesto manifesto,
    LogDeOperacoes log,
    OpcoesQuarentena opcoes,
    bool simulacao = true)
{
    private static readonly TimeSpan TempoLimiteRegExe = TimeSpan.FromSeconds(60);

    /// <summary>Cria com os caminhos padrão. O modo simulação começa LIGADO.</summary>
    public static OperacoesDestrutivas Criar(bool simulacao = true)
    {
        var opcoes = new OpcoesQuarentena();
        return new OperacoesDestrutivas(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(opcoes.ArquivoDoManifesto),
            new LogDeOperacoes(opcoes.PastaDosLogs),
            opcoes,
            simulacao);
    }

    public bool Simulacao { get; } = simulacao;

    // ================================================================ pastas

    public ResultadoOperacao MoverPastaParaQuarentena(string caminho, string programa, string regra, long? tamanhoBytes = null)
    {
        string completo;
        try
        {
            completo = Path.GetFullPath(caminho).TrimEnd('\\');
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
        if (!string.Equals(Volumes.IdDoVolume(pastaQuarentena), volumeId, StringComparison.OrdinalIgnoreCase))
        {
            // Mover entre volumes é copiar + apagar. A quarentena existe por volume justamente para evitar isso.
            return Registrar(ResultadoTipo.Falhou, $"A quarentena precisa ficar no mesmo disco de {completo}");
        }

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: moveria para a quarentena a pasta {completo}");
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
            Directory.CreateDirectory(pastaDoItem);
            Directory.Move(completo, destino);
            item.Estado = EstadoItem.EmQuarentena;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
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

        var id = Guid.NewGuid();
        var arquivoReg = Path.Combine(opcoes.PastaDosBackupsReg, id.ToString("N") + ".reg");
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
            Directory.CreateDirectory(opcoes.PastaDosBackupsReg);
            var exportacao = ExecutarRegExe("export", NomeParaRegExe(chave), arquivoReg, "/y", VisaoParaRegExe(chave.Visao));
            if (exportacao.Codigo != 0 || !File.Exists(arquivoReg) || new FileInfo(arquivoReg).Length == 0)
            {
                // Sem backup, não apaga.
                return Registrar(ResultadoTipo.Falhou, $"Não foi possível exportar {logico} (reg.exe: {exportacao.Saida.Trim()})");
            }

            manifesto.Gravar(item);
            baseKey.DeleteSubKeyTree(chave.Caminho, throwOnMissingSubKey: false);
            item.Estado = EstadoItem.EmQuarentena;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            // Pode ter apagado só uma parte da árvore: recoloca tudo a partir do backup antes de desistir.
            TentarReimportar(chave, arquivoReg);
            manifesto.Esquecer(id);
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

        using var baseKey = AbrirBase(chave.Raiz, chave.Visao);
        using var aberta = baseKey.OpenSubKey(chave.Caminho, writable: !Simulacao);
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

        try
        {
            manifesto.Gravar(item);
            aberta.DeleteValue(nomeValor, throwOnMissingValue: false);
            item.Estado = EstadoItem.EmQuarentena;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            manifesto.Esquecer(item.Id);
            return Registrar(ResultadoTipo.Falhou, $"Não foi possível apagar o valor {logico} [{nomeValor}]: {ex.Message}");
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
        var destino = Path.GetFullPath(Path.Combine(raiz, semRaiz)).TrimEnd('\\');
        var pastaQuarentena = Path.GetFullPath(opcoes.PastaDaQuarentenaNoVolume(raiz)).TrimEnd('\\');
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
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            Directory.Move(origem, destino);
            ApagarPastaVazia(Path.GetDirectoryName(origem));
            item.Estado = EstadoItem.Restaurado;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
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

        if (Simulacao)
        {
            return Registrar(ResultadoTipo.Simulado, $"SIMULAÇÃO: restauraria a chave {chave.Exibicao}", item);
        }

        var importacao = ExecutarRegExe("import", item.ArquivoReg, VisaoParaRegExe(visao));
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
        using var chaveAberta = Simulacao
            ? baseKey.OpenSubKey(item.CaminhoChave, writable: false)
            : baseKey.CreateSubKey(item.CaminhoChave, writable: true);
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
            chaveAberta!.SetValue(item.NomeValor, valor.Value.Dado, valor.Value.Tipo);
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
                    var pastaQuarentena = Path.GetFullPath(opcoes.PastaDaQuarentenaNoVolume(raiz)).TrimEnd('\\');
                    if (!pastaDoItem.StartsWith(pastaQuarentena + @"\", StringComparison.OrdinalIgnoreCase))
                    {
                        return Registrar(ResultadoTipo.Bloqueado, $"Caminho fora da pasta da quarentena: {pastaDoItem}", item);
                    }

                    if (Directory.Exists(pastaDoItem))
                    {
                        Directory.Delete(pastaDoItem, recursive: true);
                    }

                    break;

                case TipoItem.ChaveRegistro:
                    if (item.ArquivoReg is not null
                        && Path.GetFullPath(item.ArquivoReg).StartsWith(Path.GetFullPath(opcoes.PastaDosBackupsReg) + @"\", StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(item.ArquivoReg);
                    }

                    break;
            }

            item.Estado = EstadoItem.ApagadoDefinitivamente;
            manifesto.Gravar(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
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
                ExecutarRegExe("import", arquivoReg, VisaoParaRegExe(chave.Visao));
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            log.Erro($"Também não foi possível recolocar a chave a partir de {arquivoReg}: {ex.Message}");
        }
    }

    private static (int Codigo, string Saida) ExecutarRegExe(params string[] argumentos)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in argumentos)
        {
            info.ArgumentList.Add(a);
        }

        using var processo = Process.Start(info) ?? throw new InvalidOperationException("Não foi possível iniciar o reg.exe.");
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        if (!processo.WaitForExit(TempoLimiteRegExe))
        {
            processo.Kill();
            throw new InvalidOperationException("O reg.exe demorou demais.");
        }

        return (processo.ExitCode, saida.Result + erro.Result);
    }

    /// <summary>Cria a pasta da quarentena: oculta, de sistema, só Administradores e SYSTEM.</summary>
    private void PrepararPastaDaQuarentena(string pasta)
    {
        if (Directory.Exists(pasta))
        {
            return;
        }

        var info = Directory.CreateDirectory(pasta);
        if (!opcoes.ProtegerPastaDaQuarentena)
        {
            return;
        }

        var seguranca = new DirectorySecurity();
        seguranca.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var heranca = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach (var sid in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
        {
            seguranca.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(sid, null), FileSystemRights.FullControl, heranca, PropagationFlags.None, AccessControlType.Allow));
        }

        info.SetAccessControl(seguranca);
        info.Attributes |= FileAttributes.Hidden | FileAttributes.System;
    }

    /// <summary>Depois de uma falha: se a pasta já foi movida, devolve; limpa a pasta vazia do item.</summary>
    private void DesfazerMovimento(string original, string destino, string pastaDoItem)
    {
        try
        {
            if (Directory.Exists(destino) && !Directory.Exists(original))
            {
                Directory.Move(destino, original);
            }

            ApagarPastaVazia(pastaDoItem);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Erro($"Não foi possível desfazer o movimento de {original}: {ex.Message}");
        }
    }

    /// <summary>Remove uma pasta SÓ se estiver vazia (a pasta de controle de um item da quarentena).</summary>
    private static void ApagarPastaVazia(string? pasta)
    {
        if (pasta is not null && Directory.Exists(pasta) && !Directory.EnumerateFileSystemEntries(pasta).Any())
        {
            Directory.Delete(pasta, recursive: false);
        }
    }
}

using System.Diagnostics;
using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Core.Poc;

/// <summary>Resultado de um passo da prova de conceito.</summary>
public sealed record PassoPoc(string Descricao, bool Esperado, bool Obtido, string? Detalhe = null)
{
    public bool Passou => Esperado == Obtido;
}

public sealed record RelatorioPoc(IReadOnlyList<PassoPoc> Passos)
{
    public bool Passou => Passos.Count > 0 && Passos.All(p => p.Passou);
}

/// <summary>
/// Prova de conceito do registro, sem interface (argumento --poc). Confirma, no registro REAL, que:
/// criar chaves, exportar, apagar e restaurar funcionam, sem virtualização e sem cair em WOW6432Node.
/// Só mexe em chaves chamadas "KillPilotTeste" (HKCU\Software e HKLM\SOFTWARE).
/// As criações são feitas aqui (criar não é destrutivo); toda REMOÇÃO passa pela classe única
/// <see cref="OperacoesDestrutivas"/>, então a PoC também exercita a quarentena e a restauração.
/// </summary>
internal sealed class VerificacaoDeRegistro(OperacoesDestrutivas operacoes, string nomeDaChave = VerificacaoDeRegistro.NomePadrao, bool incluirHklm = true)
{
    public const string NomePadrao = "KillPilotTeste";

    private readonly List<PassoPoc> _passos = [];

    public RelatorioPoc Executar()
    {
        try
        {
            Criar();
            Verificar(existe: true, "após criar");

            var itens = Apagar("1ª remoção");
            Verificar(existe: false, "após apagar (quarentena)");
            foreach (var item in itens)
            {
                Passo($"Backup .reg existe: {item.Descricao}", true, item.ArquivoReg is not null && File.Exists(item.ArquivoReg));
            }

            foreach (var item in itens)
            {
                var r = operacoes.Restaurar(item.Id);
                Passo($"Restaurar {item.Descricao}", true, r.Tipo == ResultadoTipo.Ok, r.Mensagem);
            }

            Verificar(existe: true, "após restaurar");

            // Limpeza final: apaga de novo e elimina os backups.
            foreach (var item in Apagar("remoção final"))
            {
                var r = operacoes.ApagarDefinitivamente(item.Id);
                Passo($"Apagar definitivamente o backup de {item.Descricao}", true, r.Tipo == ResultadoTipo.Ok, r.Mensagem);
            }

            Verificar(existe: false, "no final (nada pode sobrar)");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Passo("Executar sem exceção (HKLM precisa de administrador)", true, false, ex.Message);
            Limpar();
        }

        return new RelatorioPoc(_passos);
    }

    private IEnumerable<(RaizRegistro Raiz, RegistryHive Hive, string Nome, string Caminho)> Alvos()
    {
        yield return (RaizRegistro.CurrentUser, RegistryHive.CurrentUser, "HKCU", $@"Software\{nomeDaChave}");
        if (incluirHklm)
        {
            yield return (RaizRegistro.LocalMachine, RegistryHive.LocalMachine, "HKLM", $@"SOFTWARE\{nomeDaChave}");
        }
    }

    private void Criar()
    {
        // Esta é a única criação de chave fora do executor: só vale em escopo de teste e só com nome "KillPilotTeste*".
        if (!operacoes.EscopoDeTeste || !nomeDaChave.StartsWith(NomePadrao, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A prova de conceito só roda em escopo de teste e só com chaves KillPilotTeste*.");
        }

        foreach (var (_, hive, _, caminho) in Alvos())
        {
            using var raiz = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var chave = raiz.CreateSubKey(caminho);
            chave.SetValue("Valor", "criado pelo KillPilot (prova de conceito)");
        }
    }

    private List<ItemQuarentena> Apagar(string rotulo)
    {
        var itens = new List<ItemQuarentena>();
        foreach (var (raiz, _, nome, caminho) in Alvos())
        {
            var r = operacoes.ApagarChaveParaQuarentena(new ChaveRegistroRef(raiz, VisaoRegistro.Visao64, caminho), "KillPilot (PoC)", "PoC");
            Passo($"{nome}: {rotulo} pela classe única", true, r.Tipo == ResultadoTipo.Ok, r.Mensagem);
            if (r.Item is not null)
            {
                itens.Add(r.Item);
            }
        }

        return itens;
    }

    /// <summary>Se algo deu errado no meio, tenta não deixar chaves de teste para trás (sempre pela classe única).</summary>
    private void Limpar()
    {
        foreach (var (raiz, _, _, caminho) in Alvos())
        {
            try
            {
                operacoes.ApagarChaveParaQuarentena(new ChaveRegistroRef(raiz, VisaoRegistro.Visao64, caminho), "KillPilot (PoC)", "PoC");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // sem mais o que fazer: o passo que falhou já está no relatório.
            }
        }
    }

    /// <summary>Confere por caminhos independentes. O reg.exe é um processo à parte (64 bits).</summary>
    private void Verificar(bool existe, string quando)
    {
        foreach (var (_, hive, nome, caminho) in Alvos())
        {
            using var r64 = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var c64 = r64.OpenSubKey(caminho);
            Passo($"{nome} {quando}: visão de 64 bits {(existe ? "tem" : "não tem")} a chave", existe, c64 is not null);
            Passo($"{nome} {quando}: reg.exe (processo externo) {(existe ? "enxerga" : "não enxerga")} a chave", existe, ExisteViaRegExe($@"{nome}\{caminho}"));
        }

        if (incluirHklm)
        {
            // Se a escrita tivesse caído na visão de 32 bits, a chave apareceria aqui.
            using var r32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            using var c32 = r32.OpenSubKey($@"SOFTWARE\{nomeDaChave}");
            Passo($@"HKLM {quando}: visão de 32 bits (WOW6432Node) NÃO tem a chave", false, c32 is not null);
        }

        // Se a escrita tivesse sido virtualizada, iria para o VirtualStore do usuário.
        using var vs = Registry.CurrentUser.OpenSubKey($@"Software\Classes\VirtualStore\MACHINE\SOFTWARE\{nomeDaChave}");
        Passo($"{quando}: VirtualStore NÃO tem a chave (sem virtualização)", false, vs is not null);
    }

    private void Passo(string descricao, bool esperado, bool obtido, string? detalhe = null) =>
        _passos.Add(new PassoPoc(descricao, esperado, obtido, detalhe));

    private static bool ExisteViaRegExe(string caminhoCompleto)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("query");
        info.ArgumentList.Add(caminhoCompleto);
        info.ArgumentList.Add("/reg:64");

        using var processo = Process.Start(info) ?? throw new InvalidOperationException("Não foi possível iniciar o reg.exe.");
        processo.StandardOutput.ReadToEnd();
        processo.StandardError.ReadToEnd();
        processo.WaitForExit();
        return processo.ExitCode == 0;
    }
}

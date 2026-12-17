using System.Security;
using KillPilot.Core.Protecao;
using Microsoft.Win32;

namespace KillPilot.Core.Residuos;

/// <summary>Leitura do registro de verdade. Nunca escreve nem apaga.</summary>
public sealed class RegistroReal : IRegistro
{
    public bool ChaveExiste(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        using var chave = Abrir(raiz, visao, caminho);
        return chave is not null;
    }

    public IReadOnlyList<string> Subchaves(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        using var chave = Abrir(raiz, visao, caminho);
        try
        {
            return chave is null ? [] : chave.GetSubKeyNames();
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }

    public IReadOnlyList<ValorDeRegistro> Valores(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        using var chave = Abrir(raiz, visao, caminho);
        if (chave is null)
        {
            return [];
        }

        var resultado = new List<ValorDeRegistro>();
        try
        {
            foreach (var nome in chave.GetValueNames())
            {
                resultado.Add(new ValorDeRegistro(nome, chave.GetValueKind(nome), chave.GetValue(nome)));
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Devolve o que deu para ler.
        }

        return resultado;
    }

    private static RegistryKey? Abrir(RaizRegistro raiz, VisaoRegistro visao, string caminho)
    {
        try
        {
            var hive = raiz == RaizRegistro.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            var vista = visao == VisaoRegistro.Visao32 ? RegistryView.Registry32 : RegistryView.Registry64;
            using var baseKey = RegistryKey.OpenBaseKey(hive, vista);
            return baseKey.OpenSubKey(caminho, writable: false);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
    }
}

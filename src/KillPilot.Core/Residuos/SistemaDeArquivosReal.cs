namespace KillPilot.Core.Residuos;

/// <summary>Leitura do disco de verdade. Nunca escreve nem apaga.</summary>
public sealed class SistemaDeArquivosReal : ISistemaDeArquivos
{
    public bool PastaExiste(string caminho) => Directory.Exists(caminho);

    public bool ArquivoExiste(string caminho) => File.Exists(caminho);

    public IReadOnlyList<string> Subpastas(string pasta)
    {
        try
        {
            var opcoes = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            return [.. Directory.EnumerateDirectories(pasta, "*", opcoes)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public long? TamanhoDaPasta(string pasta, CancellationToken cancelamento)
    {
        try
        {
            var opcoes = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
            };
            long total = 0;
            foreach (var arquivo in new DirectoryInfo(pasta).EnumerateFiles("*", opcoes))
            {
                cancelamento.ThrowIfCancellationRequested();
                total += arquivo.Length;
            }

            return total;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IReadOnlyList<EntradaDeDisco> Entradas(string pasta, int profundidade, int maximo)
    {
        var resultado = new List<EntradaDeDisco>();
        Percorrer(pasta, profundidade, maximo, resultado);
        return resultado;
    }

    private static void Percorrer(string pasta, int profundidade, int maximo, List<EntradaDeDisco> destino)
    {
        if (profundidade <= 0 || destino.Count >= maximo)
        {
            return;
        }

        try
        {
            var opcoes = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var arquivo in Directory.EnumerateFiles(pasta, "*", opcoes))
            {
                if (destino.Count >= maximo)
                {
                    return;
                }

                destino.Add(new EntradaDeDisco(Path.GetFileName(arquivo), false));
            }

            foreach (var sub in Directory.EnumerateDirectories(pasta, "*", opcoes))
            {
                if (destino.Count >= maximo)
                {
                    return;
                }

                destino.Add(new EntradaDeDisco(Path.GetFileName(sub), true));
                Percorrer(sub, profundidade - 1, maximo, destino);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Pasta ilegível: segue com o que já foi lido.
        }
    }
}

namespace KillPilot.Core.Programas;

/// <summary>Soma o tamanho dos arquivos de uma pasta. Pensada para rodar em segundo plano.</summary>
public static class CalculadoraTamanhoPasta
{
    /// <returns>O tamanho em bytes, ou <c>null</c> se a pasta não existir ou não houver nada para somar.</returns>
    public static Task<long?> CalcularAsync(string? pasta, CancellationToken cancelamento = default) =>
        Task.Run(() => Calcular(pasta, cancelamento), cancelamento);

    private static long? Calcular(string? pasta, CancellationToken cancelamento)
    {
        if (string.IsNullOrWhiteSpace(pasta))
        {
            return null;
        }

        // Alguns instaladores gravam o caminho entre aspas.
        pasta = pasta.Trim().Trim('"');
        if (!Directory.Exists(pasta))
        {
            return null;
        }

        var opcoes = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            // Não seguir junções nem links simbólicos: evita laços e contar o mesmo dado duas vezes.
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        long total = 0;
        var achou = false;
        foreach (var arquivo in new DirectoryInfo(pasta).EnumerateFiles("*", opcoes))
        {
            cancelamento.ThrowIfCancellationRequested();
            try
            {
                total += arquivo.Length;
                achou = true;
            }
            catch (IOException)
            {
                // Arquivo sumiu no meio da varredura: ignorar.
            }
        }

        return achou ? total : null;
    }
}

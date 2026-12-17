namespace KillPilot.Core.Quarentena;

/// <summary>Registra cada operação em um arquivo de texto por dia.</summary>
public sealed class LogDeOperacoes(string pasta)
{
    private readonly object _trava = new();

    public string Pasta { get; } = pasta;

    public void Info(string mensagem) => Escrever("INFO", mensagem);

    public void Aviso(string mensagem) => Escrever("AVISO", mensagem);

    public void Erro(string mensagem) => Escrever("ERRO", mensagem);

    private void Escrever(string nivel, string mensagem)
    {
        try
        {
            lock (_trava)
            {
                Directory.CreateDirectory(Pasta);
                var arquivo = Path.Combine(Pasta, $"killpilot-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(arquivo, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{nivel}] {mensagem}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // O log nunca pode derrubar uma operação.
        }
    }
}

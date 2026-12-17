using KillPilot.Core.Programas;

namespace KillPilot.Tests;

public class ListaDeProgramasTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 17);

    [Theory]
    [InlineData(500L * 1024 * 1024, true)]
    [InlineData(500L * 1024 * 1024 - 1, false)]
    [InlineData(5L * 1024 * 1024 * 1024, true)]
    [InlineData(0L, false)]
    [InlineData(null, false)]
    public void Grandes_exige_500_MB_ou_mais_e_ignora_tamanho_desconhecido(long? tamanho, bool esperado) =>
        Assert.Equal(esperado, RegrasDeLista.Corresponde(FiltroProgramas.Grandes, tamanho, null, Hoje));

    [Theory]
    [InlineData("2026-12-17", true)]
    [InlineData("2026-11-17", true)] // exatamente 30 dias
    [InlineData("2026-11-16", false)] // 31 dias
    [InlineData("2027-01-01", false)] // data no futuro (registro errado)
    public void Recentes_considera_os_ultimos_30_dias(string data, bool esperado) =>
        Assert.Equal(esperado, RegrasDeLista.Corresponde(FiltroProgramas.Recentes, null, DateOnly.Parse(data), Hoje));

    [Fact]
    public void Recentes_sem_data_nao_entra() =>
        Assert.False(RegrasDeLista.Corresponde(FiltroProgramas.Recentes, 1, null, Hoje));

    [Fact]
    public void Todos_aceita_tudo() =>
        Assert.True(RegrasDeLista.Corresponde(FiltroProgramas.Todos, null, null, Hoje));

    [Theory]
    [InlineData("zip", "7-Zip", null, true)]
    [InlineData("IGOR", "7-Zip", "Igor Pavlov", true)]
    [InlineData("acao", "Ação Rápida", null, true)] // sem acento
    [InlineData("  ", "7-Zip", null, true)]
    [InlineData(null, "7-Zip", null, true)]
    [InlineData("vlc", "7-Zip", "Igor Pavlov", false)]
    public void Busca_ignora_maiusculas_e_acentos(string? busca, string nome, string? editor, bool esperado) =>
        Assert.Equal(esperado, RegrasDeLista.CorrespondeBusca(busca, nome, editor));

    [Theory]
    [InlineData("20260105", 2026, 1, 5)]
    [InlineData("2026/01/05", 2026, 1, 5)]
    [InlineData(" 20260105 ", 2026, 1, 5)]
    public void Data_de_instalacao_valida(string texto, int ano, int mes, int dia) =>
        Assert.Equal(new DateOnly(ano, mes, dia), DataInstalacao.Interpretar(texto));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("00000000")]
    [InlineData("20261345")]
    [InlineData("ontem")]
    public void Data_de_instalacao_invalida_vira_nula(string? texto) =>
        Assert.Null(DataInstalacao.Interpretar(texto));

    [Fact]
    public void Data_formatada_em_dia_mes_ano() =>
        Assert.Equal("05/01/2026", DataInstalacao.Formatar(new DateOnly(2026, 1, 5)));

    [Theory]
    [InlineData(null, "—")]
    [InlineData(0L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(6L * 1024 * 1024 + 900L * 1024, "6,88 MB")]
    [InlineData(846L * 1024 * 1024, "846 MB")]
    [InlineData(3L * 1024 * 1024 * 1024 + 420L * 1024 * 1024, "3,41 GB")]
    [InlineData(12L * 1024 * 1024 * 1024 + 400L * 1024 * 1024, "12,4 GB")]
    public void Tamanho_formatado_com_virgula(long? bytes, string esperado) =>
        Assert.Equal(esperado, FormatadorTamanho.Formatar(bytes));

    [Fact]
    public async Task Calculadora_soma_arquivos_das_subpastas()
    {
        var raiz = Directory.CreateTempSubdirectory("killpilot-teste-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(raiz, "sub"));
            await File.WriteAllBytesAsync(Path.Combine(raiz, "a.bin"), new byte[100], TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(raiz, "sub", "b.bin"), new byte[50], TestContext.Current.CancellationToken);

            Assert.Equal(150, await CalculadoraTamanhoPasta.CalcularAsync(raiz, TestContext.Current.CancellationToken));
            Assert.Equal(150, await CalculadoraTamanhoPasta.CalcularAsync($"\"{raiz}\"", TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(raiz, recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\pasta\que\nao\existe\killpilot")]
    public async Task Calculadora_devolve_nulo_sem_pasta_valida(string? pasta) =>
        Assert.Null(await CalculadoraTamanhoPasta.CalcularAsync(pasta, TestContext.Current.CancellationToken));
}

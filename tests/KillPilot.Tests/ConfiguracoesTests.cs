using KillPilot.Core.Configuracoes;

namespace KillPilot.Tests;

public sealed class ConfiguracoesTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("killpilot-cfg-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private string Arquivo => Path.Combine(_pasta, "configuracoes.json");

    [Fact]
    public void Sem_arquivo_os_padroes_sao_seguros()
    {
        var c = ConfiguracoesDoApp.Carregar(Arquivo);

        Assert.True(c.Simulacao);
        Assert.True(c.CriarPontoDeRestauracao);
        Assert.Equal(TemaDoApp.Sistema, c.Tema);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ isto não é json")]
    [InlineData("null")]
    [InlineData("{\"Tema\": 99}")]
    public void Arquivo_corrompido_volta_ao_padrao_seguro(string conteudo)
    {
        File.WriteAllText(Arquivo, conteudo);

        var c = ConfiguracoesDoApp.Carregar(Arquivo);

        Assert.True(c.Simulacao);
        Assert.Equal(TemaDoApp.Sistema, c.Tema);
    }

    [Fact]
    public void Salvar_e_carregar_mantem_os_valores_e_nao_deixa_temporario()
    {
        new ConfiguracoesDoApp { Simulacao = false, CriarPontoDeRestauracao = false, Tema = TemaDoApp.Escuro }.Salvar(Arquivo);

        var c = ConfiguracoesDoApp.Carregar(Arquivo);

        Assert.False(c.Simulacao);
        Assert.False(c.CriarPontoDeRestauracao);
        Assert.Equal(TemaDoApp.Escuro, c.Tema);
        Assert.False(File.Exists(Arquivo + ".tmp"));
    }

    [Fact]
    public void Arquivo_sem_o_campo_simulacao_continua_com_simulacao_ligada()
    {
        File.WriteAllText(Arquivo, "{\"Tema\": 1}");

        Assert.True(ConfiguracoesDoApp.Carregar(Arquivo).Simulacao);
    }
}

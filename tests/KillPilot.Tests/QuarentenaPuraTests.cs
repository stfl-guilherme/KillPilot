using KillPilot.Core.Protecao;
using KillPilot.Core.Quarentena;
using KillPilot.Core.Residuos;
using Microsoft.Win32;

namespace KillPilot.Tests;

/// <summary>Quarentena: partes que NÃO alteram disco nem registro (serialização, manifesto, volume, padrões).</summary>
public sealed class QuarentenaPuraTests : IDisposable
{
    private readonly string _raiz = Directory.CreateTempSubdirectory("killpilot-pura-").FullName;

    public void Dispose() => Directory.Delete(_raiz, recursive: true);

    [Fact]
    public void A_simulacao_comeca_ligada_por_padrao()
    {
        Assert.True(OperacoesDestrutivas.Criar().Simulacao);
        Assert.True(OperacoesDestrutivas.ComExecutorReal(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(Path.Combine(_raiz, "m.json")),
            new LogDeOperacoes(Path.Combine(_raiz, "logs")),
            new OpcoesQuarentena { PastaDeDados = _raiz }).Simulacao);
        Assert.True(new OperacoesDestrutivas(
            new ListaProtecao(AmbienteDoSistema.Atual()),
            new GerenciadorManifesto(Path.Combine(_raiz, "m.json")),
            new LogDeOperacoes(Path.Combine(_raiz, "logs")),
            new OpcoesQuarentena { PastaDeDados = _raiz },
            new ExecutorFalso()).Simulacao);
    }

    [Fact]
    public void Volume_tem_id_estavel_e_volta_para_a_raiz()
    {
        var id = Volumes.IdDoVolume(_raiz);

        Assert.NotNull(id);
        Assert.StartsWith(@"\\?\Volume{", id);
        Assert.Equal(Path.GetPathRoot(_raiz), Volumes.RaizDoVolume(id), ignoreCase: true);
        Assert.Null(Volumes.RaizDoVolume(@"\\?\Volume{00000000-0000-0000-0000-000000000000}\"));
    }

    [Theory]
    [InlineData(RegistryValueKind.String, "texto")]
    [InlineData(RegistryValueKind.ExpandString, "%PATH%\\x")]
    [InlineData(RegistryValueKind.DWord, int.MinValue)]
    [InlineData(RegistryValueKind.QWord, long.MaxValue)]
    public void Valores_simples_fazem_ida_e_volta(RegistryValueKind tipo, object dado)
    {
        var s = SerializadorDeValor.Serializar(tipo, dado)!.Value;
        var volta = SerializadorDeValor.Desserializar(s.Tipo, s.Dado)!.Value;

        Assert.Equal((tipo, dado), (volta.Tipo, volta.Dado));
    }

    [Fact]
    public void Binario_e_multistring_fazem_ida_e_volta()
    {
        var b = SerializadorDeValor.Serializar(RegistryValueKind.Binary, new byte[] { 0, 255, 7 })!.Value;
        Assert.Equal(new byte[] { 0, 255, 7 }, (byte[])SerializadorDeValor.Desserializar(b.Tipo, b.Dado)!.Value.Dado);

        var m = SerializadorDeValor.Serializar(RegistryValueKind.MultiString, new[] { "a", "b" })!.Value;
        Assert.Equal(new[] { "a", "b" }, (string[])SerializadorDeValor.Desserializar(m.Tipo, m.Dado)!.Value.Dado);
    }

    [Fact]
    public void Tipo_desconhecido_nao_e_serializado_e_dado_corrompido_nao_e_lido()
    {
        Assert.Null(SerializadorDeValor.Serializar(RegistryValueKind.Unknown, new byte[] { 1 }));
        Assert.Null(SerializadorDeValor.Desserializar("DWord", "não é número"));
        Assert.Null(SerializadorDeValor.Desserializar("Binary", "###"));
        Assert.Null(SerializadorDeValor.Desserializar("Inventado", "x"));
    }

    [Fact]
    public void Manifesto_grava_atualiza_e_esquece()
    {
        var m = new GerenciadorManifesto(Path.Combine(_raiz, "quarentena.json"));
        var item = new ItemQuarentena { Id = Guid.NewGuid(), Programa = "X", Tipo = TipoItem.Pasta, Estado = EstadoItem.EmQuarentena, DataUtc = DateTime.UtcNow };

        m.Gravar(item);
        item.Estado = EstadoItem.Restaurado;
        m.Gravar(item);

        Assert.Equal(EstadoItem.Restaurado, Assert.Single(new GerenciadorManifesto(m.Arquivo).Itens()).Estado);
        m.Esquecer(item.Id);
        Assert.Empty(m.Itens());
        Assert.False(File.Exists(m.Arquivo + ".tmp"));
    }
}

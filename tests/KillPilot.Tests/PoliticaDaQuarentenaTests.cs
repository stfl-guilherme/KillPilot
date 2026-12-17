using KillPilot.Core.Quarentena;

namespace KillPilot.Tests;

public class PoliticaDaQuarentenaTests
{
    private static readonly DateTime Agora = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    private static ItemQuarentena Com(int diasAtras) => new() { DataUtc = Agora.AddDays(-diasAtras).AddHours(-1) };

    [Theory]
    [InlineData(0, false)]
    [InlineData(6, false)]
    [InlineData(7, true)]
    [InlineData(29, true)]
    public void Contador_fica_ambar_a_partir_do_dia_7(int dias, bool ambar) =>
        Assert.Equal(ambar, PoliticaDaQuarentena.EmAlerta(Com(dias), Agora));

    [Fact]
    public void Texto_do_contador_e_limitado_a_30()
    {
        Assert.Equal("Dia 3 de 30", PoliticaDaQuarentena.TextoDoContador(Com(3), Agora));
        Assert.Equal("Dia 29 de 30", PoliticaDaQuarentena.TextoDoContador(Com(29), Agora));
    }

    [Theory]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(45, true)]
    public void Depois_do_dia_30_o_prazo_esta_vencido(int dias, bool vencido)
    {
        Assert.Equal(vencido, PoliticaDaQuarentena.Vencido(Com(dias), Agora));
        if (vencido)
        {
            Assert.Equal("Prazo vencido", PoliticaDaQuarentena.TextoDoContador(Com(dias), Agora));
        }
    }

    [Fact]
    public void Total_ocupado_soma_so_o_que_esta_em_quarentena()
    {
        var itens = new[]
        {
            new ItemQuarentena { Estado = EstadoItem.EmQuarentena, TamanhoBytes = 100 },
            new ItemQuarentena { Estado = EstadoItem.EmQuarentena, TamanhoBytes = null },
            new ItemQuarentena { Estado = EstadoItem.Restaurado, TamanhoBytes = 999 },
        };
        Assert.Equal(100, PoliticaDaQuarentena.TotalOcupado(itens));
    }

    [Fact]
    public void Data_no_futuro_nao_da_dia_negativo() =>
        Assert.Equal(0, PoliticaDaQuarentena.Dias(new ItemQuarentena { DataUtc = Agora.AddDays(2) }, Agora));
}

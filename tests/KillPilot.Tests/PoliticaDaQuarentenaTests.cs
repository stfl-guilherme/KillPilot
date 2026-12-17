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
        Assert.Equal("Dia 30 de 30", PoliticaDaQuarentena.TextoDoContador(Com(45), Agora));
    }

    [Fact]
    public void Data_no_futuro_nao_da_dia_negativo() =>
        Assert.Equal(0, PoliticaDaQuarentena.Dias(new ItemQuarentena { DataUtc = Agora.AddDays(2) }, Agora));
}

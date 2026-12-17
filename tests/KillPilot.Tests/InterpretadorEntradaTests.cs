using KillPilot.Core.Programas;

namespace KillPilot.Tests;

public class InterpretadorEntradaTests
{
    private static ProgramaInstalado? Interpretar(Dictionary<string, object?> valores) =>
        InterpretadorEntrada.Interpretar(
            "chave",
            @"HKLM\teste\chave",
            OrigemRegistro.MaquinaPrograma64,
            nome => valores.GetValueOrDefault(nome));

    private static Dictionary<string, object?> Valido() => new()
    {
        ["DisplayName"] = "7-Zip",
        ["UninstallString"] = @"C:\Program Files\7-Zip\Uninstall.exe",
    };

    [Fact]
    public void Entrada_valida_vira_programa()
    {
        var valores = Valido();
        valores["Publisher"] = "Igor Pavlov";
        valores["DisplayVersion"] = "24.08";

        var programa = Interpretar(valores);

        Assert.NotNull(programa);
        Assert.Equal("7-Zip", programa.Nome);
        Assert.Equal("Igor Pavlov", programa.Editor);
        Assert.Equal("24.08", programa.Versao);
    }

    [Theory]
    [InlineData("DisplayName")]
    [InlineData("UninstallString")]
    public void Sem_nome_ou_sem_desinstalador_fica_escondida(string valorAusente)
    {
        var valores = Valido();
        valores.Remove(valorAusente);

        Assert.Null(Interpretar(valores));
    }

    [Fact]
    public void Nome_so_com_espacos_conta_como_ausente()
    {
        var valores = Valido();
        valores["DisplayName"] = "   ";

        Assert.Null(Interpretar(valores));
    }

    [Fact]
    public void Componente_de_sistema_fica_escondido()
    {
        var valores = Valido();
        valores["SystemComponent"] = 1;

        Assert.Null(Interpretar(valores));
    }

    [Fact]
    public void SystemComponent_zero_nao_esconde()
    {
        var valores = Valido();
        valores["SystemComponent"] = 0;

        Assert.NotNull(Interpretar(valores));
    }

    [Fact]
    public void Entrada_com_pai_fica_escondida()
    {
        var valores = Valido();
        valores["ParentKeyName"] = "OperatingSystem";

        Assert.Null(Interpretar(valores));
    }

    [Theory]
    [InlineData("Update")]
    [InlineData("hotfix")]
    [InlineData("Security Update")]
    [InlineData("Update Rollup")]
    [InlineData("Service Pack")]
    public void Atualizacoes_ficam_escondidas(string tipo)
    {
        var valores = Valido();
        valores["ReleaseType"] = tipo;

        Assert.Null(Interpretar(valores));
    }

    [Fact]
    public void Tipo_de_lancamento_comum_nao_esconde()
    {
        var valores = Valido();
        valores["ReleaseType"] = "Application";

        Assert.NotNull(Interpretar(valores));
    }

    [Fact]
    public void Tamanho_estimado_vem_em_kb_e_vira_bytes()
    {
        var valores = Valido();
        valores["EstimatedSize"] = 2048;

        Assert.Equal(2048L * 1024, Interpretar(valores)!.TamanhoEstimadoBytes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(null)]
    [InlineData("abc")]
    public void Tamanho_ausente_zero_ou_invalido_vira_nulo(object? valor)
    {
        var valores = Valido();
        valores["EstimatedSize"] = valor;

        Assert.Null(Interpretar(valores)!.TamanhoEstimadoBytes);
    }

    [Fact]
    public void Tamanho_gravado_como_texto_e_aceito()
    {
        var valores = Valido();
        valores["EstimatedSize"] = "100";

        Assert.Equal(100L * 1024, Interpretar(valores)!.TamanhoEstimadoBytes);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using KillPilot.Core.Configuracoes;
using KillPilot.Core.Protecao;
using KillPilot.Core.Seguranca;

namespace KillPilot.App.ViewModels;

/// <summary>Configurações: Aparência, Proteção e Sobre. Tudo grava em %ProgramData%\KillPilot\configuracoes.json.</summary>
public sealed partial class ConfiguracoesViewModel : ObservableObject
{
    private readonly ConfiguracoesDoApp _config = ConfiguracoesDoApp.Carregar(ConfiguracoesDoApp.ArquivoPadrao);

    public ConfiguracoesViewModel()
    {
        Simulacao = _config.Simulacao;
        CriarPonto = _config.CriarPontoDeRestauracao;
        IndiceDoTema = (int)_config.Tema;
        TravaAtiva = !TravaDeSeguranca.LiberadoForaDoSandbox && !DeteccaoDeSandbox.EstaNoSandbox();
    }

    [ObservableProperty]
    public partial bool Simulacao { get; set; }

    [ObservableProperty]
    public partial bool CriarPonto { get; set; }

    [ObservableProperty]
    public partial int IndiceDoTema { get; set; }

    public bool TravaAtiva { get; }

    public string TextoDaTrava => TravaDeSeguranca.Mensagem;

    public IReadOnlyList<string> ListaDeProtecao { get; } = new ListaProtecao(AmbienteDoSistema.Atual()).Resumo();

    public string Versao { get; } = typeof(ConfiguracoesViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    partial void OnCriarPontoChanged(bool value)
    {
        _config.CriarPontoDeRestauracao = value;
        Salvar();
    }

    partial void OnIndiceDoTemaChanged(int value)
    {
        if (Enum.IsDefined(typeof(TemaDoApp), value))
        {
            _config.Tema = (TemaDoApp)value;
            Salvar();
            App.AplicarTema(_config.Tema);
        }
    }

    /// <summary>Liga a simulação (sem confirmação) ou grava o desligamento já confirmado pelo usuário em diálogo.</summary>
    public void DefinirSimulacao(bool ligada)
    {
        Simulacao = ligada;
        _config.Simulacao = ligada;
        Salvar();
    }

    private void Salvar()
    {
        try
        {
            _config.Salvar(ConfiguracoesDoApp.ArquivoPadrao);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem acesso à pasta de dados: a configuração vale só até fechar o app.
        }
    }
}

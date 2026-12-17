namespace KillPilot.Core.Quarentena;

/// <summary>Regras de tempo da quarentena: 30 dias; o contador fica âmbar a partir do dia 7.</summary>
public static class PoliticaDaQuarentena
{
    public const int LimiteEmDias = 30;
    public const int AlertaAPartirDoDia = 7;

    /// <summary>Dias inteiros desde que o item entrou na quarentena (nunca negativo).</summary>
    public static int Dias(ItemQuarentena item, DateTime agoraUtc) =>
        Math.Max(0, (int)(agoraUtc - item.DataUtc).TotalDays);

    public static bool EmAlerta(ItemQuarentena item, DateTime agoraUtc) => Dias(item, agoraUtc) >= AlertaAPartirDoDia;

    /// <summary>Passou dos 30 dias: o item não some sozinho; a tela mostra "Prazo vencido" e destaca o Apagar definitivamente.</summary>
    public static bool Vencido(ItemQuarentena item, DateTime agoraUtc) => Dias(item, agoraUtc) >= LimiteEmDias;

    public static string TextoDoContador(ItemQuarentena item, DateTime agoraUtc) =>
        Vencido(item, agoraUtc) ? "Prazo vencido" : $"Dia {Dias(item, agoraUtc)} de {LimiteEmDias}";

    /// <summary>Soma dos tamanhos gravados dos itens que estão em quarentena (chaves e valores não têm tamanho).</summary>
    public static long TotalOcupado(IEnumerable<ItemQuarentena> itens) =>
        itens.Where(i => i.Estado == EstadoItem.EmQuarentena).Sum(i => i.TamanhoBytes ?? 0);
}

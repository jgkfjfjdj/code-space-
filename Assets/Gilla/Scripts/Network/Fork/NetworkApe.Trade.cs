// Redux addition: this ape's side of a trade (GillaTrade). Only its own player changes it:
//  - TradeWith: who it wants to trade with (a trade is open when two players want each other);
//  - TradeOffer: what it puts in (GillaTrade.Offer, encoded: "LABEL=count|...", a pet as "=kind");
//  - TradeAgree: the deal it agreed to (a hash of both offers; 0: hasn't agreed);
//  - TradeDone: the deal it has carried out (so the other side can finish, and both can tidy up).
// The four are on one object, so the other game always sees them together.
using Fusion;

public partial class NetworkApe
{
    public const int TradeOfferLength = 120;

    [Networked] private PlayerRef TradeWithNet { get; set; }
    [Networked] private NetworkString<_128> TradeOfferNet { get; set; }
    [Networked] private int TradeAgreeNet { get; set; }
    [Networked] private int TradeDoneNet { get; set; }

    public PlayerRef TradeWith
    {
        get { return Live ? TradeWithNet : PlayerRef.None; }
    }

    public string TradeOffer
    {
        get { return Live ? TradeOfferNet.ToString() : ""; }
    }

    public int TradeAgree
    {
        get { return Live ? TradeAgreeNet : 0; }
    }

    public int TradeDone
    {
        get { return Live ? TradeDoneNet : 0; }
    }

    private bool OwnTrade
    {
        get { return Object != null && Object.HasStateAuthority; }
    }

    // Your own game: your side of it.
    public void SetTrade(PlayerRef with, string offer, int agree, int done)
    {
        if (!OwnTrade)
        {
            return;
        }
        if (offer == null) offer = "";
        if (offer.Length > TradeOfferLength) offer = offer.Substring(0, TradeOfferLength);
        if (TradeWithNet != with) TradeWithNet = with;
        if (TradeOfferNet.ToString() != offer) TradeOfferNet = offer;
        if (TradeAgreeNet != agree) TradeAgreeNet = agree;
        if (TradeDoneNet != done) TradeDoneNet = done;
    }
}

// Redux addition: the room's music (GillaMusic). The room's master client plays host: its ape carries the
// song (MusicTrack, 1-8), which song of the room's it is (MusicSeq, one more each time a song starts) and
// how far into it it is (MusicAt, seconds, written every frame), so everyone, a late joiner too, hears
// the same thing at the same time. Every ape carries its own vote for the next song (MusicVote) and its
// vote to skip this one (MusicSkip: the song's MusicSeq + 1, low byte, so an old vote never counts).
using Fusion;

public partial class NetworkApe
{
    [Networked] private byte MusicTrackNet { get; set; }
    [Networked] private ushort MusicSeqNet { get; set; }
    [Networked] private float MusicAtNet { get; set; }
    [Networked] private byte MusicVoteNet { get; set; }
    [Networked] private byte MusicSkipNet { get; set; }

    public byte MusicTrack
    {
        get { return Live ? MusicTrackNet : (byte)0; }
    }

    public ushort MusicSeq
    {
        get { return Live ? MusicSeqNet : (ushort)0; }
    }

    public float MusicAt
    {
        get { return Live ? MusicAtNet : 0f; }
    }

    public byte MusicVote
    {
        get { return Live ? MusicVoteNet : (byte)0; }
    }

    public byte MusicSkip
    {
        get { return Live ? MusicSkipNet : (byte)0; }
    }

    private bool OwnMusic
    {
        get { return Object != null && Object.HasStateAuthority; }
    }

    // The host's game: what the room hears (track 0: this ape isn't the host).
    public void SetMusicHost(byte track, ushort seq, float at)
    {
        if (!OwnMusic) return;
        if (MusicTrackNet != track) MusicTrackNet = track;
        if (MusicSeqNet != seq) MusicSeqNet = seq;
        if (MusicAtNet != at) MusicAtNet = at;
    }

    // Your own game: your votes.
    public void SetMusicVote(byte vote, byte skip)
    {
        if (!OwnMusic) return;
        if (MusicVoteNet != vote) MusicVoteNet = vote;
        if (MusicSkipNet != skip) MusicSkipNet = skip;
    }
}

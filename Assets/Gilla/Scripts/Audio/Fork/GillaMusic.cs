// Redux addition: the room music player. Eight songs of the fork's own, made as they play (no audio files:
// a little synth, below, plays each song's chords, bass, lead and drums from a few numbers), heard by
// everyone in the room together: the room's master client plays host (NetworkApe.Music.cs) and everyone
// follows its song and how far in it is. On the computer's MUSIC page (GillaComputer.Music.cs) you vote for
// the next song (the most votes wins when this one ends; none: the next in the list) or vote to skip this
// one (more than half the room: skipped). Outside a room it plays to you alone.
// How loud: the MUSIC page's own volume (kept on this device, 0 off - 100, 50 to start), through the
// game's Music mixer group (so the AUDIO page's MUSIC row turns it down too). It's quieter in the shop,
// where the shop's own boombox plays.
// The synth is a pure function of the sample number, so seeking to any point (a late joiner, a jump) gives
// exactly what everyone else hears there.
using System.Collections.Generic;
using UnityEngine;

public class GillaMusic : MonoBehaviour
{
    public const int Rate = 22050;
    private const string Key = "Gilla.RoomMusic";
    private const float Loudest = 0.2f;
    private const float Resync = 0.75f;          // s off before it jumps to where the host is
    private const float ShopDuck = 0.25f;

    // ---- The songs ----

    public struct Song
    {
        public string name;
        public float bpm;
        public int root;           // MIDI note of the key
        public int scale;          // Scales
        public int progression;    // Progressions
        public int lead;           // 0 triangle, 1 soft square, 2 soft saw
        public int[] bass;         // steps (of 16) the bass plays on
        public int drums;          // 0 straight, 1 four on the floor, 2 laid back
        public uint seed;
        public int bars;
    }

    public static readonly Song[] Songs =
    {
        new Song { name = "MOSSY CAVES", bpm = 96, root = 57, scale = 1, progression = 2, lead = 0, bass = new[] { 0, 6, 8, 14 }, drums = 0, seed = 11, bars = 48 },
        new Song { name = "BANANA BOUNCE", bpm = 124, root = 60, scale = 0, progression = 0, lead = 1, bass = new[] { 0, 4, 8, 12 }, drums = 1, seed = 23, bars = 56 },
        new Song { name = "NEON CANOPY", bpm = 118, root = 62, scale = 2, progression = 3, lead = 2, bass = new[] { 0, 3, 8, 11 }, drums = 1, seed = 37, bars = 56 },
        new Song { name = "LAVA LOUNGE", bpm = 88, root = 55, scale = 1, progression = 1, lead = 0, bass = new[] { 0, 8, 10 }, drums = 2, seed = 41, bars = 40 },
        new Song { name = "MOONLIT VINES", bpm = 76, root = 64, scale = 1, progression = 2, lead = 0, bass = new[] { 0, 8 }, drums = 2, seed = 53, bars = 36 },
        new Song { name = "PIXEL PARADE", bpm = 132, root = 65, scale = 0, progression = 1, lead = 1, bass = new[] { 0, 4, 8, 12 }, drums = 0, seed = 67, bars = 64 },
        new Song { name = "DEEP MINES DUB", bpm = 84, root = 52, scale = 2, progression = 3, lead = 2, bass = new[] { 0, 6, 8, 14 }, drums = 2, seed = 79, bars = 40 },
        new Song { name = "SUNNY SWING", bpm = 110, root = 67, scale = 0, progression = 0, lead = 0, bass = new[] { 0, 6, 8, 12 }, drums = 0, seed = 97, bars = 48 },
    };

    private static readonly int[][] Scales =
    {
        new[] { 0, 2, 4, 5, 7, 9, 11 },    // major
        new[] { 0, 2, 3, 5, 7, 8, 10 },    // minor
        new[] { 0, 2, 3, 5, 7, 9, 10 },    // dorian
    };

    // The chord (a scale degree, 0-6) of each of four bars, over and over.
    private static readonly int[][] Progressions =
    {
        new[] { 0, 5, 3, 4 },
        new[] { 0, 3, 4, 3 },
        new[] { 5, 3, 0, 4 },
        new[] { 0, 0, 3, 4 },
    };

    public static int Count
    {
        get { return Songs.Length; }
    }

    // A song's length, in samples and seconds.
    public static long SamplesOf(int track)
    {
        Song s = Songs[Mathf.Clamp(track, 1, Songs.Length) - 1];
        return (long)(StepSamples(s) * 16.0 * s.bars);
    }

    public static float SecondsOf(int track)
    {
        return SamplesOf(track) / (float)Rate;
    }

    public static double StepSamples(Song s)
    {
        return Rate * 60.0 / s.bpm / 4.0;
    }

    // ---- The synth (pure: what sample n of a song is) ----

    public static uint Hash(uint a, uint b, uint c)
    {
        uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u) * 0x85EBCA6Bu ^ (c + 0x1B873593u) * 0xC2B2AE35u;
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        h *= 0x297A2D39u;
        h ^= h >> 15;
        return h;
    }

    private static float Unit(uint h)
    {
        return (h & 0xFFFFFF) / 16777216f;
    }

    private static float[] midi;

    public static float Midi(int note)
    {
        if (midi == null)
        {
            float[] m = new float[128];
            for (int i = 0; i < 128; i++) m[i] = 440f * Mathf.Pow(2f, (i - 69) / 12f);
            midi = m;
        }
        return midi[Mathf.Clamp(note, 0, 127)];
    }

    // A scale degree (any, even negative or past 7) as a MIDI note.
    public static int NoteOf(Song s, int degree, int octave)
    {
        int[] sc = Scales[Mathf.Clamp(s.scale, 0, Scales.Length - 1)];
        int o = degree >= 0 ? degree / 7 : (degree - 6) / 7;
        int d = degree - o * 7;
        return s.root + 12 * (octave + o) + sc[d];
    }

    public static int ChordOf(Song s, int bar)
    {
        int[] p = Progressions[Mathf.Clamp(s.progression, 0, Progressions.Length - 1)];
        return p[((bar % 4) + 4) % 4];
    }

    // Which part of the song a bar is in: 0 the A part, 1 the B part (its own tune), A again at the end.
    public static int Section(Song s, int bar)
    {
        int third = Mathf.Max(4, (s.bars / 3) / 4 * 4);
        return bar >= third && bar < third * 2 ? 1 : 0;
    }

    // The lead's note that starts at a step (-1: none starts there).
    public static int LeadAt(Song s, int step)
    {
        int bar = step / 16;
        int st = step % 16;
        if (bar < 2 || bar >= s.bars - 1) return -1;   // the intro and the last bar have no tune
        int sec = Section(s, bar);
        uint h = Hash(s.seed, (uint)(sec * 4 + bar % 4), (uint)st);
        float density = st % 4 == 0 ? 0.7f : st % 2 == 0 ? 0.45f : 0.1f;
        if (st != 0 && Unit(h) > density) return -1;
        int chord = ChordOf(s, bar);
        uint h2 = Hash(s.seed + 1u, (uint)(sec * 4 + bar % 4), (uint)st);
        // mostly chord tones, sometimes the note between
        int pick = (int)(h2 % 5u);
        int degree = chord + (pick == 0 ? 0 : pick == 1 ? 2 : pick == 2 ? 4 : pick == 3 ? 7 : 1);
        return NoteOf(s, degree, 1);
    }

    private static float Wave(int kind, float phase)
    {
        phase -= Mathf.Floor(phase);
        switch (kind)
        {
            case 1:
                {
                    float x = Mathf.Sin(phase * 2f * Mathf.PI) * 3f;
                    return x / (1f + Mathf.Abs(x));                      // a soft square
                }
            case 2:
                return (2f * phase - 1f) * 0.6f + Mathf.Sin(phase * 2f * Mathf.PI) * 0.3f;   // a soft saw
            default:
                return 1f - 4f * Mathf.Abs(phase - 0.5f);                // triangle
        }
    }

    private static float Noise(long n)
    {
        return Unit(Hash((uint)n, (uint)(n >> 24), 7u)) * 2f - 1f;
    }

    private static bool Has(int[] steps, int st)
    {
        for (int i = 0; i < steps.Length; i++) if (steps[i] == st) return true;
        return false;
    }

    private static bool Kick(int drums, int st)
    {
        switch (drums)
        {
            case 1: return st % 4 == 0;
            case 2: return st == 0 || st == 10;
            default: return st == 0 || st == 8;
        }
    }

    private static bool Snare(int drums, int st)
    {
        return drums == 2 ? st == 8 : st == 4 || st == 12;
    }

    private static bool Hat(int drums, int st)
    {
        switch (drums)
        {
            case 1: return st % 4 == 2;
            case 2: return true;
            default: return st % 2 == 0;
        }
    }

    // Sample n of a song (-1 to 1).
    public static float Sample(Song s, long n)
    {
        double sps = StepSamples(s);
        long total = (long)(sps * 16.0 * s.bars);
        if (n < 0 || n >= total) return 0f;
        int step = (int)(n / sps);
        int bar = step / 16;
        int st = step % 16;
        float inStep = (float)((n - step * sps) / Rate);
        float stepLen = (float)(sps / Rate);
        int chord = ChordOf(s, bar);
        float mix = 0f;
        float t;

        // pad: the chord, soft, all bar long (eased in and out at the bar's ends, so a change doesn't click)
        t = (float)((n - bar * 16 * sps) / Rate);
        float barLen = stepLen * 16f;
        float edge = Mathf.Min(1f, t / 0.04f) * Mathf.Min(1f, (barLen - t) / 0.04f);
        for (int k = 0; k < 3; k++)
        {
            float f = Midi(NoteOf(s, chord + k * 2, 0));
            mix += Mathf.Sin(2f * Mathf.PI * f * t) * 0.045f * edge;
        }

        // arpeggio: chord tones going up, an eighth each (not in the intro)
        if (bar >= 1)
        {
            int eighth = st / 2;
            float te = inStep + (st % 2) * stepLen;
            float f = Midi(NoteOf(s, chord + (eighth % 3) * 2, 1));
            mix += Mathf.Sin(2f * Mathf.PI * f * te) * Mathf.Exp(-te * 9f) * 0.06f;
        }

        // bass: on the song's steps, until the next one
        {
            int back = 0;
            while (back < 16 && !Has(s.bass, ((st - back) % 16 + 16) % 16)) back++;
            if (back < 16)
            {
                float tb = inStep + back * stepLen;
                int b2 = (step - back) / 16;
                float f = Midi(NoteOf(s, ChordOf(s, b2), -2));
                float ph = f * tb;
                float w = 0.6f * Wave(0, ph) + 0.4f * Wave(1, ph);
                mix += w * Mathf.Exp(-tb * 3f) * 0.22f;
            }
        }

        // lead: the latest note started in the last four steps
        for (int back = 0; back < 4; back++)
        {
            int note = LeadAt(s, step - back);
            if (note < 0) continue;
            float tl = inStep + back * stepLen;
            float env = Mathf.Min(1f, tl / 0.008f) * Mathf.Exp(-tl * 3.5f);
            float f = Midi(note);
            float vib = 1f + 0.004f * Mathf.Sin(2f * Mathf.PI * 5.5f * tl) * Mathf.Clamp01(tl * 4f);
            mix += Wave(s.lead, f * vib * tl) * env * 0.13f;
            break;
        }

        // drums (from the second bar)
        if (bar >= 1 || st >= 8)
        {
            if (Kick(s.drums, st))
            {
                // a sine falling from 135 Hz to 45 Hz (its phase: the sweep's integral)
                float ph = 45f * inStep + 90f * (1f - Mathf.Exp(-inStep * 30f)) / 30f;
                mix += Mathf.Sin(2f * Mathf.PI * ph) * Mathf.Exp(-inStep * 9f) * 0.45f;
            }
            if (Snare(s.drums, st) && bar >= 2)
            {
                mix += (Noise(n) * 0.7f + Mathf.Sin(2f * Mathf.PI * 185f * inStep) * 0.3f) * Mathf.Exp(-inStep * 18f) * 0.22f;
            }
            if (Hat(s.drums, st))
            {
                float hn = Noise(n) - Noise(n - 1);
                mix += hn * Mathf.Exp(-inStep * 60f) * (st % 4 == 2 ? 0.07f : 0.045f);
            }
        }

        // fade in over the first bar, out over the last
        double barSamples = sps * 16.0;
        float fadeIn = Mathf.Clamp01((float)(n / barSamples));
        float fadeOut = Mathf.Clamp01((float)((total - n) / barSamples));
        mix *= Mathf.Min(1f, 0.3f + 0.7f * fadeIn) * fadeOut;
        return mix / (1f + Mathf.Abs(mix));   // soft clip
    }

    // ---- Who plays what next (pure) ----

    // The next song: the most votes (a tie: the first after this one), else the next in the list.
    public static int NextTrack(int current, int count, IList<int> votes)
    {
        int[] tally = new int[count + 1];
        int most = 0;
        for (int i = 0; i < votes.Count; i++)
        {
            int v = votes[i];
            if (v >= 1 && v <= count)
            {
                tally[v]++;
                if (tally[v] > most) most = tally[v];
            }
        }
        int start = current >= 1 && current <= count ? current : 0;
        if (most > 0)
        {
            for (int k = 1; k <= count; k++)
            {
                int t = (start + k - 1) % count + 1;
                if (tally[t] == most) return t;
            }
        }
        return start % count + 1;
    }

    public static bool SkipPasses(int skips, int players)
    {
        return players > 0 && skips * 2 > players;
    }

    public static byte SkipMark(ushort seq)
    {
        return (byte)(((seq & 0xFF) + 1) & 0xFF);
    }

    // ---- Playing ----

    private static GillaMusic here;
    private static bool loaded;
    private static int percent = 50;

    private AudioSource source;
    private AudioClip clip;
    private int clipTrack;
    private long readAt;
    private Song reading;

    // what you hear
    private int track = 1;
    private ushort seq;
    private float at;
    private bool playing;

    // your votes
    private static int vote;
    private static bool skipVoted;
    private static ushort skipSeq;

    private readonly List<NetworkApe> players = new List<NetworkApe>();
    private readonly List<int> votes = new List<int>();

    public static int Percent
    {
        get
        {
            if (!loaded)
            {
                loaded = true;
                percent = Mathf.Clamp(PlayerPrefs.GetInt(Key, 50), 0, 100);
            }
            return percent;
        }
        set
        {
            int p = Mathf.Clamp(value, 0, 100);
            if (loaded && p == percent) return;
            loaded = true;
            percent = p;
            PlayerPrefs.SetInt(Key, p);
            PlayerPrefs.Save();
        }
    }

    public static int NowTrack
    {
        get { return here != null ? here.track : 0; }
    }

    public static float NowAt
    {
        get { return here != null ? here.at : 0f; }
    }

    public static int MyVote
    {
        get { return vote; }
    }

    public static bool SkipVoted
    {
        get { return here != null && skipVoted && skipSeq == here.seq; }
    }

    // How many in the room want a song next, and want this one skipped.
    public static int VotesFor(int t)
    {
        if (here == null) return 0;
        int n = 0;
        for (int i = 0; i < here.players.Count; i++) if (here.players[i] != null && here.players[i].MusicVote == t) n++;
        return n;
    }

    public static int Skips
    {
        get { return here != null ? here.CountSkips() : 0; }
    }

    public static int Listeners
    {
        get { return here != null ? Mathf.Max(1, here.players.Count) : 1; }
    }

    public static void Vote(int t)
    {
        vote = vote == t ? 0 : Mathf.Clamp(t, 0, Count);
    }

    public static void VoteSkip()
    {
        if (here == null) return;
        if (SkipVoted)
        {
            skipVoted = false;
            return;
        }
        skipVoted = true;
        skipSeq = here.seq;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Forget()
    {
        here = null;
        loaded = false;
        percent = 50;
        vote = 0;
        skipVoted = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (here != null) return;
        GameObject go = new GameObject("GillaMusic");
        DontDestroyOnLoad(go);
        here = go.AddComponent<GillaMusic>();
    }

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.priority = 40;
        track = 1 + (int)(Hash((uint)System.DateTime.UtcNow.Ticks, 1, 2) % (uint)Songs.Length);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (source.outputAudioMixerGroup == null)
        {
            source.outputAudioMixerGroup = GillaAudioVolume.Group(GillaAudioVolume.Kind.Music);
        }
        NetworkApe me = NetworkApe.Local;
        NetworkBootstrap boot = NetworkBootstrap.Instance;
        Fusion.NetworkRunner runner = boot != null && !boot.Joining && boot.Runner != null && boot.Runner.IsRunning ? boot.Runner : null;
        GillaForkModes.Players(players);
        if (runner == null || me == null || me.Object == null || !me.Object.IsValid)
        {
            // on your own: your own songs, your vote picks the next
            at += dt;
            if (at >= SecondsOf(track) || (skipVoted && skipSeq == seq))
            {
                votes.Clear();
                if (vote > 0) votes.Add(vote);
                Next(NextTrack(track, Count, votes));
            }
        }
        else
        {
            me.SetMusicVote((byte)vote, skipVoted ? SkipMark(skipSeq) : (byte)0);
            if (runner.IsSharedModeMasterClient)
            {
                Host(me);
            }
            else if (me.MusicTrack != 0)
            {
                me.SetMusicHost(0, 0, 0f);
            }
            NetworkApe host = Hosting();
            if (host != null && host != me)
            {
                if (host.MusicTrack != track || host.MusicSeq != seq)
                {
                    if (vote == host.MusicTrack && host.MusicSeq != seq) vote = 0;   // you got your song
                    track = Mathf.Clamp(host.MusicTrack, 1, Count);
                    seq = host.MusicSeq;
                    playing = false;
                }
                at = host.MusicAt;
            }
            else if (host == null)
            {
                at += dt;   // nobody hosting this moment: carry on as we were
            }
        }
        Play(dt);
    }

    // The master client: carry the room's music on, and start the next song when it's time.
    private void Host(NetworkApe me)
    {
        if (me.MusicTrack == 0)
        {
            // just became host: go on from what we were hearing, so the room doesn't jump
            ushort top = seq;
            for (int i = 0; i < players.Count; i++) if (players[i] != null && players[i].MusicSeq > top) top = players[i].MusicSeq;
            seq = top;
        }
        else
        {
            at = me.MusicAt + Time.unscaledDeltaTime;
        }
        bool over = at >= SecondsOf(track);
        bool skip = SkipPasses(CountSkips(), players.Count);
        if (over || skip)
        {
            votes.Clear();
            for (int i = 0; i < players.Count; i++) if (players[i] != null && players[i].MusicVote > 0) votes.Add(players[i].MusicVote);
            int next = NextTrack(track, Count, votes);
            if (vote == next) vote = 0;
            Next(next);
        }
        me.SetMusicHost((byte)track, seq, at);
    }

    private void Next(int t)
    {
        track = Mathf.Clamp(t, 1, Count);
        seq++;
        at = 0f;
        playing = false;
        skipVoted = false;
    }

    private int CountSkips()
    {
        byte mark = SkipMark(seq);
        int n = 0;
        for (int i = 0; i < players.Count; i++) if (players[i] != null && players[i].MusicSkip == mark) n++;
        return n;
    }

    // The ape playing host: the newest song (MusicSeq), of those that have one.
    private NetworkApe Hosting()
    {
        NetworkApe best = null;
        for (int i = 0; i < players.Count; i++)
        {
            NetworkApe a = players[i];
            if (a == null || a.MusicTrack == 0) continue;
            if (best == null || (ushort)(a.MusicSeq - best.MusicSeq) < 0x8000 && a.MusicSeq != best.MusicSeq) best = a;
        }
        return best;
    }

    private void Play(float dt)
    {
        float volume = Loudest * Percent / 100f;
        Camera cam = Camera.main;
        if (cam != null && GillaBoombox.InShopArea(cam.transform.position)) volume *= ShopDuck;
        source.volume = Mathf.MoveTowards(source.volume, volume, dt * 0.5f);
        if (Percent <= 0)
        {
            if (source.isPlaying && source.volume <= 0.001f) source.Stop();
            playing = false;
            return;
        }
        if (!playing || clipTrack != track || clip == null)
        {
            MakeClip(track);
            source.clip = clip;
            source.time = Mathf.Clamp(at, 0f, Mathf.Max(0f, clip.length - 0.1f));
            source.Play();
            playing = true;
            return;
        }
        if (!source.isPlaying)
        {
            if (at < clip.length - 0.2f)
            {
                source.time = Mathf.Clamp(at, 0f, clip.length - 0.1f);
                source.Play();
            }
            return;
        }
        if (Mathf.Abs(source.time - at) > Resync && at < clip.length - 0.2f)
        {
            source.time = at;
        }
    }

    private void MakeClip(int t)
    {
        if (clip != null && clipTrack == t) return;
        if (clip != null)
        {
            source.Stop();
            source.clip = null;
            Destroy(clip);
        }
        clipTrack = t;
        reading = Songs[t - 1];
        readAt = 0;
        clip = AudioClip.Create("Gilla Song " + reading.name, (int)SamplesOf(t), 1, Rate, true, Read, Seek);
    }

    // Unity asks for the next part of the song as it plays (and Seek when it jumps).
    private void Read(float[] data)
    {
        Song s = reading;
        long n = readAt;
        for (int i = 0; i < data.Length; i++) data[i] = Sample(s, n + i);
        readAt = n + data.Length;
    }

    private void Seek(int position)
    {
        readAt = position;
    }
}

// Redux addition (anti-cheat): an int kept masked in memory, so a memory editor (Cheat Engine, GameGuardian)
// searching for your coins can't find them, and one that changes the masked bits is caught: the value no
// longer matches its check, GillaAntiCheat hears of it (once a session), and every read still gives the
// last good value (kept masked a second way) until the field is next set.
// It turns into and from an int by itself, so a field can change type without its uses changing.
using System.Threading;

public struct GillaSecureInt
{
    private int masked;
    private int key;
    private int check;
    private int good;           // masked a second way: what's given back if the first is tampered with

    private static int seed = (int)System.DateTime.UtcNow.Ticks ^ 0x2F6B19C3;

    private static int NewKey()
    {
        int k;
        do
        {
            k = Interlocked.Add(ref seed, unchecked((int)0x9E3779B9));
            k ^= k << 13;
            k ^= k >> 17;
            k ^= k << 5;
        } while (k == 0);
        return k;
    }

    public static int Check(int value, int key)
    {
        unchecked
        {
            int h = value * (int)0x5BD1E995 ^ key;
            h ^= (int)((uint)h >> 15);
            h *= (int)0x27D4EB2D;
            return h ^ (int)((uint)h >> 13) ^ 0x1B873593;
        }
    }

    public GillaSecureInt(int value)
    {
        key = NewKey();
        masked = value ^ key;
        check = Check(value, key);
        good = ~value ^ (key * 31);
    }

    public int Value
    {
        get
        {
            if (key == 0)
            {
                return 0;   // never set (a struct's default)
            }
            int v = masked ^ key;
            if (check == Check(v, key))
            {
                return v;
            }
            int was = ~(good ^ (key * 31));
            GillaAntiCheat.MemoryTampered("a protected number");
            return was;
        }
    }

    // Tampered with, without telling anyone (for tests).
    public bool Intact
    {
        get { return key == 0 || check == Check(masked ^ key, key); }
    }

    public static implicit operator int(GillaSecureInt s)
    {
        return s.Value;
    }

    public static implicit operator GillaSecureInt(int v)
    {
        return new GillaSecureInt(v);
    }

    public override string ToString()
    {
        return Value.ToString();
    }

    // For tests: what a memory editor does, changing the masked number.
    public void PokeForTest(int raw)
    {
        masked = raw;
    }
}

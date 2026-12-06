// Redux addition: the pet that follows this ape around (GillaPets). Only its own player changes it,
// from what it owns and wears on the computer's PETS page. Also the pet's level (1-10) and the trick it's
// doing (PetTrick: a count in the high 4 bits, so the same trick twice still shows, the trick in the low 4).
using Fusion;

public partial class NetworkApe
{
    [Networked] private byte PetNet { get; set; }
    [Networked] private byte PetLevelNet { get; set; }
    [Networked] private byte PetTrickNet { get; set; }

    public byte PetLevel
    {
        get { return Live ? PetLevelNet : (byte)0; }
    }

    public byte PetTrick
    {
        get { return Live ? PetTrickNet : (byte)0; }
    }

    // Your own game: your pet's level, and a trick for everyone to see it do.
    public void SetPetLevel(byte level)
    {
        if (Object == null || !Object.HasStateAuthority || PetLevelNet == level)
        {
            return;
        }
        PetLevelNet = level;
    }

    public void DoPetTrick(byte trick)
    {
        if (Object == null || !Object.HasStateAuthority)
        {
            return;
        }
        int count = ((PetTrickNet >> 4) + 1) & 0xF;
        PetTrickNet = (byte)((count << 4) | (trick & 0xF));
    }

    public byte PetKind
    {
        get { return Live ? PetNet : (byte)0; }
    }

    // Your own game: the pet you've got out (0: none).
    public void SetPet(byte kind)
    {
        if (Object == null || !Object.HasStateAuthority || PetNet == kind)
        {
            return;
        }
        PetNet = kind;
    }
}

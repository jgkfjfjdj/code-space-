// Redux addition: the pet that follows this ape around (GillaPets). Only its own player changes it,
// from what it owns and wears on the computer's PETS page.
using Fusion;

public partial class NetworkApe
{
    [Networked] private byte PetNet { get; set; }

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

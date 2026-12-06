// Redux addition: this ape's part in GUN PVP (GillaGunPvp), ported from Keo's "GunPVP Minimal" package
// (PUN) to Fusion: its health (kept as the damage it's taken), kills and deaths, and where its gun points.
// Only its own player changes them. A shooter's game asks the one it hit to take the damage
// (RPC_GunHit -> its state authority, which checks it); that player's game tells everyone when it dies.
using Fusion;
using UnityEngine;

public partial class NetworkApe
{
    public const int GunFullHealth = 100;

    [Networked] private byte GunHurtNet { get; set; }
    [Networked] private ushort GunKillsNet { get; set; }
    [Networked] private ushort GunDeathsNet { get; set; }
    [Networked] private Vector3 GunAimNet { get; set; }

    public int GunHealth
    {
        get { return Live ? Mathf.Max(GunFullHealth - GunHurtNet, 0) : GunFullHealth; }
    }

    public int GunKills
    {
        get { return Live ? GunKillsNet : 0; }
    }

    public int GunDeaths
    {
        get { return Live ? GunDeathsNet : 0; }
    }

    public Vector3 GunAim
    {
        get { return Live ? GunAimNet : Vector3.zero; }
    }

    private bool OwnGun
    {
        get { return Object != null && Object.HasStateAuthority; }
    }

    // Your own game: where your gun points, and health coming back.
    public void SetGunAim(Vector3 aim)
    {
        if (OwnGun && (GunAimNet - aim).sqrMagnitude > 1e-4f) GunAimNet = aim;
    }

    public void SetGunHurt(int hurt)
    {
        if (OwnGun) GunHurtNet = (byte)Mathf.Clamp(hurt, 0, GunFullHealth);
    }

    public void AddGunKill()
    {
        if (OwnGun && GunKillsNet < ushort.MaxValue) GunKillsNet++;
    }

    public void AddGunDeath()
    {
        if (OwnGun && GunDeathsNet < ushort.MaxValue) GunDeathsNet++;
    }

    // To everyone: this ape fired, from a muzzle to where the shot stopped (hit: 0 nothing, 1 a wall, 2 a player).
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GunShot(Vector3 from, Vector3 to, byte hit)
    {
        GillaGunPvp.Fired(this, from, to, hit);
    }

    // From a shooter: you were hit for this much (your own game checks it: GillaGunPvp.WasHit).
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_GunHit(PlayerRef by, byte damage, RpcInfo info = default)
    {
        if (!info.Source.IsNone && info.Source != by)
        {
            return;     // someone claiming another player's shot
        }
        GillaGunPvp.WasHit(this, by, damage);
    }

    // To everyone: this ape was shot dead by `by` (and it's gone back to the spawn).
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GunDied(PlayerRef by)
    {
        GillaGunPvp.Died(this, by);
    }
}

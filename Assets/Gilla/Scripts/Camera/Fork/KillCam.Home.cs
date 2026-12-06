// Redux addition: where SendHome puts you (the place's respawn point, else where you started), for
// GillaGunPvp's safe zone.
using UnityEngine;

public partial class KillCam
{
    public Vector3 HomeSpot
    {
        get
        {
            Transform back = Back();
            return back != null ? back.position : spawnPos;
        }
    }
}

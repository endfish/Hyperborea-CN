namespace Hyperborea;
public class SavedZoneState
{
    public uint ZoneId;
    public Vector3 Position;
    public float Rotation;

    public SavedZoneState(uint zoneId, Vector3 position, float rotation = 0)
    {
        this.ZoneId = zoneId;
        this.Position = position;
        this.Rotation = rotation;
    }
}

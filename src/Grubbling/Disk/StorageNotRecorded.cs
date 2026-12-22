namespace Grubbling.Disk;

// The needed entities that the recorder's history does not name. Shared by the storage summary and the storage tool, so both
// say the same thing. Pure.
public static class StorageNotRecorded
{
    // neededBy maps each needed entity to the reason. recorded is every entity the recorder's history named in the window.
    public static List<NotRecordedEntity> Find(Dictionary<string, string> neededBy, HashSet<string> recorded)
    {
        var missing = new List<NotRecordedEntity>();
        foreach (var (entityId, reason) in neededBy)
        {
            if (!recorded.Contains(entityId))
            {
                missing.Add(new NotRecordedEntity(entityId, reason));
            }
        }

        return missing;
    }
}

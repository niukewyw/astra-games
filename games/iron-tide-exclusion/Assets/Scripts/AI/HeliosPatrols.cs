using UnityEngine;

// Each deployment owns its arrays. Stable names and order also identify
// defeated guards in saves and bind their visual and navigation probes.
internal static class HeliosPatrols
{
    internal static MareDeck.Patrol[] Create(Vector3? restoredAt = null)
    {
        var posts = new[]
        {
            Post("Sentinel_A", EnemyType.Scout, Point(-8f, 7.5f), Point(-14f, 4f), Point(-8f, 1f)),
            // Start on the archive side of EastCover. Patrol south along
            // the barrier before turning into the machinery aisle.
            Post("Sentinel_B", EnemyType.Guardian, Point(14.5f, 8.5f), Point(14f, 5f), Point(8f, 3f)),
            Post("Sentinel_C", EnemyType.Scout, Point(-8f, -4f), Point(-14f, -7f), Point(-7f, -10f)),
            // The south cabinet is serviced from the north side of the
            // low barrier. The first sightline opens as either side rounds it.
            Post("Sentinel_D", EnemyType.Guardian, Point(13.3f, -4.55f), Point(14f, 0f), Point(8f, 5f))
        };
        // A restored pilot can be standing on the first mark, especially
        // beside Relay B. Rotate the same loop once before creating bodies.
        if (restoredAt.HasValue)
        {
            foreach (var post in posts)
            {
                var path = post.points;
                var delta = path[0] - restoredAt.Value;
                delta.y = 0;
                if (delta.sqrMagnitude >= 1.5f * 1.5f) continue;
                var first = path[0];
                path[0] = path[1];
                path[1] = path[2];
                path[2] = first;
            }
        }
        return posts;
    }

    private static Vector3 Point(float x, float z) => new Vector3(x, 1f, z);

    private static MareDeck.Patrol Post(string id, EnemyType type, Vector3 first, Vector3 second, Vector3 last)
        => new MareDeck.Patrol { id = id, type = type, points = new[] { first, second, last } };
}

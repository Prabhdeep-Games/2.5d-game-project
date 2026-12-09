using UnityEngine;

namespace TheSpaceBetween
{
    /// <summary>
    /// A stretch of route that bends away from the straight side-scrolling line, such as a spiral stair. While the player
    /// is on it, it turns the player's sideways movement into movement along itself, and says which way the body faces.
    /// Set it on PlaceholderPlayerController.MovementPath; whoever sets it clears it again.
    /// </summary>
    public interface IPlayerPath
    {
        /// <summary>
        /// Turns this frame's movement into movement along the path. Its X is the sideways movement the keys asked for
        /// (positive is right on screen) and its Y the vertical speed, which must be kept. Returns the velocity to move with.
        /// </summary>
        Vector3 Steer(Vector3 position, Vector3 velocity, float deltaTime);

        /// <summary>The way the body should face along the path, flat. Zero keeps the usual left or right facing.</summary>
        Vector3 FacingDirection { get; }
    }
}

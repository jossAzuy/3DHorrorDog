using UnityEngine;

/// <summary>
/// Forwards OnAnimatorMove to the DogController when the Animator is on a child object.
/// Added automatically by DogController at runtime; you don't need to add it yourself.
/// Having OnAnimatorMove here also stops the Animator from moving the child model
/// away from the dog's collider.
/// </summary>
[AddComponentMenu("")] // hidden from the Add Component menu
public class DogRootMotionRelay : MonoBehaviour
{
    [HideInInspector]
    public DogController owner;

    private void OnAnimatorMove()
    {
        if (owner != null)
            owner.HandleAnimatorMove();
    }
}

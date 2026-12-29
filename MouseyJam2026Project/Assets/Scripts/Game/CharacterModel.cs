using UnityEngine;

public class CharacterModel : MonoBehaviour
{
	public AudioClip[] StepClips;
	public AudioClip[] FlapClips;

	public bool MuteInKitchen;

	public void ANIM_Step()
	{
		if (this.MuteInKitchen && !PlayerController.IsInDiningArea)
		{
			return;
		}

		AudioManager.Instance.PlaySound(this.StepClips, 0.8f, 1.2f);
	}

	public void ANIM_Flap()
	{
		AudioManager.Instance.PlaySound(this.FlapClips, 0.8f, 1.2f, 0.3f);
	}
}
using UnityEngine;

public class AnimatedGain : MonoBehaviour
{
	public TMPro.TextMeshProUGUI Label;
	public Animator Animator;

	public void Show(float amount)
	{
		this.Label.text = $"+${amount.ToString("0.00")}";
		this.Animator.Play("GainAppear", 0, 0f);
	}
}

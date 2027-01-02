using UnityEngine;

public class DecorationInterface : MonoBehaviour
{
	public static DecorationInterface Instance;

	public Animator Animator;

	private void Awake()
	{
		Instance = this;
	}

	public void ShowFromShop()
	{
		if (!PlayerController.IsInDiningArea)
		{
			KitchenArea.Instance.Exit.StartCoroutine(CameraManager.Instance.Teleport(PlayerController.Instance, KitchenArea.Instance.Exit));
		}

		this.Animator.Play("HideShopShowDeco");
	}

	public void UI_GoToShop()
	{
		ShopInterface.Instance.ShowFromDeco();
	}

	public void UI_GoToNextDay()
	{
		this.Animator.Play("HideDeco");
		GameManager.Instance.UI_GoToNextDay();
	}
}
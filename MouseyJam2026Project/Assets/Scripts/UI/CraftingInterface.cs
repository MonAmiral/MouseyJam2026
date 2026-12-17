using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CraftingInterface : MonoBehaviour
{
	public static CraftingInterface Instance;

	public Animator Animator;

	private CraftingIngredientButton[] buttons;

	private bool isVisible;

	private void Awake()
	{
		Instance = this;
	}

	private void Start()
	{
		this.buttons = this.GetComponentsInChildren<CraftingIngredientButton>();

		for (int i = 0; i < this.buttons.Length; i++)
		{
			this.buttons[i].Index = i;
		}
	}

	private void Update()
	{
		if (this.isVisible && Input.GetKeyDown(KeyCode.Escape))
		{
			this.EnablePlayerAndHideInterface();
		}
	}

	public void DisablePlayerAndShowInterface()
	{
		PlayerController.Instance.enabled = false;

		this.Animator.Play("CraftingShow");
		this.RefreshInventory();

		this.isVisible = true;
	}

	public void EnablePlayerAndHideInterface()
	{
		PlayerController.Instance.enabled = true;

		this.Animator.Play("CraftingHide");

		this.isVisible = false;
	}

	public void RefreshInventory()
	{
		for (int i = 0; i < this.buttons.Length; i++)
		{
			if (i < PlayerController.Instance.HeldIngredients.Count)
			{
				this.buttons[i].gameObject.SetActive(true);
				this.buttons[i].Bind(PlayerController.Instance.HeldIngredients[i]);
			}
			else
			{
				this.buttons[i].gameObject.SetActive(false);
			}
		}
	}

	public void UI_ConfirmOrder()
	{
		if (PlayerController.Instance.IngredientsOnCraftingBoard.Count > 0)
		{
			PlayerController.Instance.TryGrabIngredient(Ingredient.CompletedOrder);
		}

		this.UI_Close();
	}

	public void UI_Close()
	{
		this.EnablePlayerAndHideInterface();
	}
}
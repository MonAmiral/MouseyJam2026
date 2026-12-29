using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class CraftingInterface : MonoBehaviour
{
	public static CraftingInterface Instance;

	public Animator Animator;

	private CraftingIngredientButton[] buttons;
	private int inventoryOffset;

	[System.NonSerialized]
	public bool IsVisible;

	public Button ConfirmButton, TrashButton;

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

	public void DisablePlayerAndShowInterface()
	{
		PlayerController.Instance.enabled = false;

		this.inventoryOffset = 0;

		this.Animator.Play("CraftingShow");
		this.RefreshInventory();

		this.IsVisible = true;
	}

	public void EnablePlayerAndHideInterface()
	{
		PlayerController.Instance.enabled = true;

		this.Animator.Play("CraftingHide");

		this.IsVisible = false;
	}

	public void RefreshInventory()
	{
		if (PlayerController.Instance.HeldIngredients.Count > 0)
		{
			if (this.buttons.Length >= PlayerController.Instance.HeldIngredients.Count)
			{
				this.inventoryOffset = 0;
			}

			for (int i = 0; i < this.buttons.Length; i++)
			{
				if (i >= PlayerController.Instance.HeldIngredients.Count)
				{
					this.buttons[i].gameObject.SetActive(false);
					continue;
				}

				int heldIngredientIndex = (i + this.inventoryOffset) % PlayerController.Instance.HeldIngredients.Count;
				if (heldIngredientIndex < PlayerController.Instance.HeldIngredients.Count)
				{
					this.buttons[i].gameObject.SetActive(true);
					this.buttons[i].Bind(heldIngredientIndex, PlayerController.Instance.HeldIngredients[heldIngredientIndex]);
				}
				else
				{
					this.buttons[i].gameObject.SetActive(false);
				}
			}
		}
		else
		{
			for (int i = 0; i < this.buttons.Length; i++)
			{
				this.buttons[i].gameObject.SetActive(false);
			}
		}

		this.ConfirmButton.interactable = PlayerController.Instance.IngredientsOnCraftingBoard.Count > 0 && (PlayerController.Instance.IngredientsInBag1.Count == 0 || PlayerController.Instance.IngredientsInBag2.Count == 0);
		this.TrashButton.interactable = PlayerController.Instance.IngredientsOnCraftingBoard.Count > 0;
	}

	public void UI_ConfirmOrder()
	{
		if (PlayerController.Instance.IngredientsOnCraftingBoard.Count > 0)
		{
			if (PlayerController.Instance.IngredientsInBag1.Count == 0)
			{
				PlayerController.Instance.IngredientsInBag1.AddRange(PlayerController.Instance.IngredientsOnCraftingBoard);
			}
			else if (PlayerController.Instance.IngredientsInBag2.Count == 0)
			{
				PlayerController.Instance.IngredientsInBag2.AddRange(PlayerController.Instance.IngredientsOnCraftingBoard);
			}
			else
			{
				throw new System.Exception();
			}

			// TODO: Play animation of putting it in the bag.

			PlayerController.Instance.IngredientsOnCraftingBoard.Clear();
			CraftingPhysicsManager.Instance.DestroyAllIngredients();

			PlayerController.Instance.TryGrabIngredient(Ingredient.CompletedOrder);
		}

		this.UI_Close();
	}

	public void UI_Trash()
	{
		PlayerController.Instance.IngredientsOnCraftingBoard.Clear();
		CraftingPhysicsManager.Instance.DestroyAllIngredients();
	}

	public void UI_Close()
	{
		this.EnablePlayerAndHideInterface();
	}

	public void UI_NextIngredient(int change)
	{
		this.inventoryOffset += change;

		if (this.inventoryOffset < 0)
		{
			this.inventoryOffset += PlayerController.Instance.HeldIngredients.Count;
		}

		this.RefreshInventory();
	}
}
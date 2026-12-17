using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WorkStation : InteractibleElement
{
	public override void Interact(PlayerController player)
	{
		player.RemoveHeldCompletedOrderIFN();
		player.HeldIngredients.Remove(Ingredient.CompletedOrder);

		CraftingInterface.Instance.DisablePlayerAndShowInterface();
	}
}
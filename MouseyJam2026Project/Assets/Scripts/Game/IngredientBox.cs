using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class IngredientBox : InteractibleElement
{
	public Ingredient Ingredient;

	public SpriteRenderer[] Renderers;

	public void SetIngredient(Ingredient ingredient)
	{
		this.IsInteractible = true;
		this.Ingredient = ingredient;

		foreach (SpriteRenderer renderer in this.Renderers)
		{
			renderer.enabled = true;
			renderer.sprite = GameManager.Instance.IngredientSprites[(int)ingredient];
		}
	}

	public void Disable()
	{
		foreach (SpriteRenderer renderer in this.Renderers)
		{
			renderer.enabled = false;
		}

		this.IsInteractible = false;
	}

	public override void Interact(PlayerController player)
	{
		// Add ingredient to player's hands.
		player.TryGrabIngredient(this.Ingredient);
	}
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class IngredientBox : InteractibleElement
{
	public Ingredient Ingredient;

	public SpriteRenderer Renderer, TooltipRenderer;
	public Sprite[] Sprites, TooltipSprites;

	public void SetIngredient(Ingredient ingredient)
	{
		this.Ingredient = ingredient;

		this.Renderer.sprite = this.Sprites[(int)ingredient];
		this.TooltipRenderer.sprite = this.TooltipSprites[(int)ingredient];
	}

	public override void Interact(PlayerController player)
	{
		// Add ingredient to player's hands.
		player.TryGrabIngredient(this.Ingredient);
	}
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TrashCan : InteractibleElement
{
	public override void Interact(PlayerController player)
	{
		// Empty player's hands.
		player.ClearIngredients();
	}
}
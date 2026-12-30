using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WorkStation : InteractibleElement
{
	public override void Interact(PlayerController player)
	{
		CraftingInterface.Instance.DisablePlayerAndShowInterface();
	}
}
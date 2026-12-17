using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class CraftingIngredientButton : MonoBehaviour
{
	public int Index;

	public Image Icon;
	public Sprite[] Sprites;

	public void Bind(Ingredient ingredient)
	{
		this.Icon.sprite = this.Sprites[(int)ingredient];
	}

	public void UI_BeginDrag()
	{
		CraftingPhysicsManager.Instance.UI_BeginDrag(this.Index);
	}

	public void UI_EndDrag()
	{
		CraftingPhysicsManager.Instance.UI_EndDrag();
	}
}
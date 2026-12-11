using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class KitchenArea : MonoBehaviour
{
	private void Start()
	{
		List<IngredientBox> boxes = new List<IngredientBox>(this.GetComponentsInChildren<IngredientBox>());
		
		for (Ingredient ingredient = Ingredient.Bread; ingredient <= Ingredient.Mustard; ingredient++)
		{
			int boxIndex = Random.Range(0, boxes.Count);
			boxes[boxIndex].SetIngredient(ingredient);
			boxes.RemoveAt(boxIndex);
		}

		for (int i = 0; i < boxes.Count; i++)
		{
			GameObject.Destroy(boxes[i]);
		}
	}
}
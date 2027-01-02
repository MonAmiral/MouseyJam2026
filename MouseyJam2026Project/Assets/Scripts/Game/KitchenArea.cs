using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class KitchenArea : MonoBehaviour
{
	public static KitchenArea Instance;

	public List<Ingredient> IngredientsToSpawn;

	public RoomExit Exit;

	private void Awake()
	{
		Instance = this;
	}

	public void Randomize()
	{
		List<IngredientBox> boxes = new List<IngredientBox>(this.GetComponentsInChildren<IngredientBox>());
		
		for (int i = 0; i < this.IngredientsToSpawn.Count; i++)
		{
			int boxIndex = Random.Range(0, boxes.Count);
			boxes[boxIndex].SetIngredient(this.IngredientsToSpawn[i]);
			boxes.RemoveAt(boxIndex);
		}

		for (int i = 0; i < boxes.Count; i++)
		{
			boxes[i].Disable();
		}
	}
}
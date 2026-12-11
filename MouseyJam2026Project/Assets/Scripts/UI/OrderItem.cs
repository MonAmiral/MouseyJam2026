using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class OrderItem : MonoBehaviour
{
	public Image[] IngredientsA, IngredientsB;

	public Sprite[] IngredientSprites;

	public void Bind(CustomerOrder orderA)
	{
		for (int i = 0; i < this.IngredientsA.Length; i++)
		{
			if (orderA.Ingredients.Count > i)
			{
				this.IngredientsA[i].enabled = true;
				this.IngredientsA[i].sprite = this.IngredientSprites[(int)orderA.Ingredients[i]];
			}
			else
			{
				this.IngredientsA[i].enabled = false;
			}
		}

		for (int i = 0; i < this.IngredientsB.Length; i++)
		{
			if (orderA.Ingredients2.Count > i)
			{
				this.IngredientsB[i].enabled = true;
				this.IngredientsB[i].sprite = this.IngredientSprites[(int)orderA.Ingredients2[i]];
			}
			else
			{
				this.IngredientsB[i].enabled = false;
			}
		}
	}
}
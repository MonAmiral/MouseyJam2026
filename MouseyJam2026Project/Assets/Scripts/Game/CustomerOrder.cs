using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomerOrder
{
	public List<Ingredient> Ingredients = new List<Ingredient>();
	public List<Ingredient> Ingredients2 = new List<Ingredient>();

	public static bool Compare(List<Ingredient> a, List<Ingredient> b)
	{
		if (a.Count != b.Count)
		{
			return false;
		}

		for (int i = 0; i < a.Count; i++)
		{
			if (a[i] != b[i])
			{
				return false;
			}
		}

		return true;
	}

	public float GetValue()
	{
		float value = 0;

		value += this.GetValue(this.Ingredients);
		value += this.GetValue(this.Ingredients2);

		return value;
	}

	private float GetValue(List<Ingredient> ingredients)
	{
		if (ingredients.Count == 0)
		{
			return 0f;
		}

		return 10 + ingredients.Count - 2;
	}
}

public enum Ingredient
{
	Bread,
	Cheese,
	Ham,
	Lettuce,
	Mustard,

	CompletedOrder,
}
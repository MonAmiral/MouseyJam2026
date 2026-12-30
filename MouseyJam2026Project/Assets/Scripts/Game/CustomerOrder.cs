using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomerOrder
{
	public List<Ingredient> Ingredients = new List<Ingredient>();
	public List<Ingredient> Ingredients2 = new List<Ingredient>();

	public CustomerController Customer;

	public static int Compare(List<Ingredient> a, List<Ingredient> b, List<bool> matches)
	{
		int mistakes = 0;
		for (int i = 0; i < a.Count; i++)
		{
			if (b.Count <= i)
			{
				matches.Add(false);
				mistakes++;

				continue;
			}

			if (a[i] == b[i])
			{
				matches.Add(true);
			}
			else
			{
				matches.Add(false);
				mistakes++;
			}
		}

		for (int i = a.Count; i < b.Count; i++)
		{
			mistakes++;
		}

		return mistakes;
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
	CompletedOrder,

	Boba,
	Bread,
	CaramelSauce,
	Cheese,
	ChocolateSauce,
	Cinnamon,
	Ham,
	Honey,
	Ketchup,
	Lettuce,
	Milk,
	Mint,
	Mustard,
	Onion,
	PattyCooked,
	PattyRaw,
	Pepperoni,
	PizzaDough,
	Tomato,
	WhippedCream
}

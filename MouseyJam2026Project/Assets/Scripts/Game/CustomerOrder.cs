using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomerOrder
{
	public List<Ingredient> Ingredients = new List<Ingredient>();
	public List<Ingredient> Ingredients2 = new List<Ingredient>();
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
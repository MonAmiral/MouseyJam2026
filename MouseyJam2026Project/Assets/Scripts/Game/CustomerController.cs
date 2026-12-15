using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomerController : MonoBehaviour
{
	public CustomerOrder Order;

	public Animator Animator;

	private Vector3 lastPosition;

	private void Start()
	{
		this.lastPosition = this.transform.position;
	}

	private void LateUpdate()
	{
		this.Animator.SetBool("IsMoving", this.lastPosition != this.transform.position);
		this.lastPosition = this.transform.position;
	}

	public void GenerateOrder()
	{
		this.Order = new CustomerOrder();

		this.GenerateIngredientsList(this.Order.Ingredients);

		if (Random.Range(0, 100) < 80)
		{
			this.GenerateIngredientsList(this.Order.Ingredients2);
		}
	}

	private void GenerateIngredientsList(List<Ingredient> ingredients)
	{
		// TODO: Sandwich or drink or anything.
		ingredients.Add(Ingredient.Bread);
		ingredients.Add(Ingredient.Lettuce);
		ingredients.Add(Ingredient.Ham);
		ingredients.Add(Ingredient.Cheese);

		if (Random.Range(0, 100) < 50)
		{
			ingredients.Add(Ingredient.Mustard);
		}
	}
}
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CraftingPhysicsIngredient : MonoBehaviour
{
	public SpriteRenderer SpriteRenderer;
	public Sprite[] Sprites;
	public Sprite TopBreadSprite;

	public Rigidbody MainRigidbody;

	[System.NonSerialized]
	public bool IsActive;

	public List<Collider> Colliders;

	public void Bind(Ingredient ingredient, int index)
	{
		if (ingredient == Ingredient.Bread && index > 0)
		{
			this.SpriteRenderer.sprite = this.TopBreadSprite;
		}
		else
		{
			this.SpriteRenderer.sprite = this.Sprites[(int)ingredient];
		}

		this.SpriteRenderer.sortingOrder = index;
	}

	public void Toggle(bool active)
	{
		this.IsActive = active;

		if (active)
		{
			this.SpriteRenderer.color = Color.white;
		}
		else
		{
			this.SpriteRenderer.color = new Color(1f, 0f, 0f, 0.5f);
		}

		for (int i = 0; i < this.Colliders.Count; i++)
		{
			this.Colliders[i].isTrigger = !active;
		}
	}

	public void Free()
	{
		this.MainRigidbody.isKinematic = false;

		this.StartCoroutine(this.MakeKinematicWhenStatic());
	}

	private IEnumerator MakeKinematicWhenStatic()
	{
		float timeImmobile = 0f;

		while (true)
		{
			yield return null;
			timeImmobile += Time.deltaTime;

			for (int i = this.Colliders.Count - 1; i >= 0; i--)
			{
				if (this.Colliders[i].attachedRigidbody.linearVelocity.magnitude > 0.1f)
				{
					timeImmobile = 0f;
					break;
				}

				if (this.Colliders[i].attachedRigidbody.angularVelocity.magnitude > 0.1f)
				{
					timeImmobile = 0f;
					break;
				}
			}

			if (timeImmobile > 1f)
			{
				break;
			}
		}

		for (int i = this.Colliders.Count - 1; i >= 0; i--)
		{
			this.Colliders[i].attachedRigidbody.isKinematic = true;
		}

		Debug.Log($"Made {this} static. Score = {CraftingPhysicsManager.Instance.EvaluateQualityLoss()}");
	}
}

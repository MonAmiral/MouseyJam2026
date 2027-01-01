using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

public class CraftingPhysicsManager : MonoBehaviour
{
	public static CraftingPhysicsManager Instance;

	public Camera Camera;
	public CraftingPhysicsIngredient IngredientPrefab;

	private int activeIngredientIndex;
	private Ingredient activeIngredientValue;
	private CraftingPhysicsIngredient activeIngredient;

	private Collider[] collidersCache = new Collider[4];
	private List<RaycastResult> raycastCache = new List<RaycastResult>();

	private List<CraftingPhysicsIngredient> ingredientInstances = new List<CraftingPhysicsIngredient>();

	public AnimationCurve PositionDifferenceScore, RotationDifferenceScore;

	private void Awake()
	{
		CraftingPhysicsManager.Instance = this;
	}

	private void FixedUpdate()
	{
		if (this.activeIngredient != null)
		{
			this.activeIngredient.MainRigidbody.MovePosition(this.GetAimedPosition());

			bool isPositionValid = this.activeIngredientValue != Ingredient.CompletedOrder && !this.IsHoveringUI() && !this.IsOverlappingCollider();
			if (this.activeIngredient.IsActive != isPositionValid)
			{
				this.activeIngredient.Toggle(isPositionValid);
			}
		}
	}

	private bool IsHoveringUI()
	{
		EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = Input.mousePosition }, this.raycastCache);
		return this.raycastCache.Count > 0;
	}

	private bool IsOverlappingCollider()
	{
		int hitCount = Physics.OverlapSphereNonAlloc(this.activeIngredient.MainRigidbody.position, 2f, collidersCache);
		for (int i = 0; i < hitCount; i++)
		{
			if (!this.activeIngredient.Colliders.Contains(collidersCache[i]))
			{
				return true;
			}
		}

		return false;
	}

	private Vector3 GetAimedPosition()
	{
		Ray ray = this.Camera.ScreenPointToRay(Input.mousePosition);
		return ray.origin + ray.direction * (this.transform.position.z - ray.origin.z) / ray.direction.z;
	}

	public float EvaluateQualityLoss()
	{
		float baseX = this.ingredientInstances[0].MainRigidbody.position.x;

		float qualityLoss = 0;
		for (int i = 0; i < this.ingredientInstances.Count; i++)
		{
			if (i > 0)
			{
				float positionDifference = this.ingredientInstances[i].MainRigidbody.position.x - baseX;
				qualityLoss += this.PositionDifferenceScore.Evaluate(positionDifference);
			}

			float rotationDifference = (this.ingredientInstances[i].MainRigidbody.transform.eulerAngles.z - 90);
			if (rotationDifference > 180)
			{
				rotationDifference -= 360;
			}
			else if (rotationDifference < -180)
			{
				rotationDifference += 360;
			}

			qualityLoss += this.RotationDifferenceScore.Evaluate(rotationDifference);
		}

		return qualityLoss;
	}

	public void DestroyAllIngredients()
	{
		for (int i = 0; i < this.ingredientInstances.Count; i++)
		{
			GameObject.Destroy(this.ingredientInstances[i].gameObject);
		}

		this.ingredientInstances.Clear();
	}

	public void UI_BeginDrag(int ingredientIndex)
	{
		Ingredient ingredient = PlayerController.Instance.HeldIngredients[ingredientIndex];

		this.activeIngredientIndex = ingredientIndex;
		this.activeIngredientValue = ingredient;

		this.activeIngredient = GameObject.Instantiate(this.IngredientPrefab, this.GetAimedPosition(), Quaternion.identity, this.transform);
		this.activeIngredient.Bind(ingredient, this.ingredientInstances.Count);
		this.activeIngredient.Toggle(false);
		this.activeIngredient.MainRigidbody.isKinematic = true;
		this.activeIngredient.gameObject.SetActive(true);

		CraftingInterface.Instance.Animator.Play("CraftingStartDrag");
	}

	public void UI_EndDrag()
	{
		if (this.activeIngredient != null)
		{
			if (this.activeIngredient.IsActive)
			{
				this.activeIngredient.Free();
				this.ingredientInstances.Add(this.activeIngredient);

				PlayerController.Instance.PutIngredientOnBoard(this.activeIngredientIndex);
				CraftingInterface.Instance.RefreshInventory();
			}
			else
			{
				GameObject.Destroy(this.activeIngredient.gameObject);
			}

			this.activeIngredient = null;
		}

		CraftingInterface.Instance.Animator.Play("CraftingEndDrag");
	}
}
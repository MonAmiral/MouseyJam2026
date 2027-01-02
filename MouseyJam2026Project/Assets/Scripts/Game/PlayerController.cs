using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
	public static PlayerController Instance;
	public static bool IsInDiningArea;

	public Rigidbody2D Rigidbody;
	public float Speed;

	public Animator Animator;

	[System.NonSerialized]
	public List<Ingredient> HeldIngredients = new List<Ingredient>();
	[System.NonSerialized]
	public List<Ingredient> IngredientsOnCraftingBoard = new List<Ingredient>();
	[System.NonSerialized]
	public List<Ingredient> IngredientsInBag1 = new List<Ingredient>();
	[System.NonSerialized]
	public List<Ingredient> IngredientsInBag2 = new List<Ingredient>();
	public float BagQuality;

	public SpriteRenderer[] HeldIngredientsSprites;
	private Vector3 ingredientLastPosition;

	private float altitude;
	private float jumpTime;
	public AnimationCurve JumpCurve;

	private InteractibleElement hoveredElement;

	[System.NonSerialized]
	public bool CanAct = true;
	[System.NonSerialized]
	public bool IsTeleporting;

	private void Awake()
	{
		PlayerController.Instance = this;
	}

	private void Start()
	{
		Application.targetFrameRate = 60;

		PlayerController.IsInDiningArea = true;
	}

	public void Update()
	{
		this.UpdateMovement();
		this.UpdateJump();
		this.UpdateInteractions();
	}

	private void LateUpdate()
	{
		if (Time.deltaTime == 0)
		{
			return;
		}

		for (int i = this.HeldIngredientsSprites.Length - 1; i >= 1; i--)
		{
			this.HeldIngredientsSprites[i].transform.localEulerAngles = this.HeldIngredientsSprites[i - 1].transform.localEulerAngles;
		}

		float velocity = (this.HeldIngredientsSprites[0].transform.position.x - this.ingredientLastPosition.x) / Time.deltaTime;
		this.HeldIngredientsSprites[0].transform.localEulerAngles = Vector3.forward * velocity;
		this.ingredientLastPosition = this.HeldIngredientsSprites[0].transform.position;
	}

	private void UpdateMovement()
	{
		Vector3 movement = Vector3.zero;

		if (this.CanAct)
		{
			movement = new Vector3(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")) * this.Speed;
		}

		this.Rigidbody.MovePosition(this.transform.position + movement * Time.deltaTime);
		this.Animator.SetBool("IsMoving", movement.sqrMagnitude > 0);
	}

	private void UpdateJump()
	{
		if (this.altitude > 0)
		{
			this.jumpTime += Time.deltaTime;
			this.altitude += this.JumpCurve.Evaluate(this.jumpTime) * Time.deltaTime;
			this.altitude = Mathf.Min(this.altitude, 5);

			if (this.altitude < 0)
			{
				this.altitude = 0;
				this.jumpTime = 0;
			}

			this.Animator.SetFloat("Altitude", this.altitude);
		}

		if (this.CanAct && Input.GetButtonDown("Jump"))
		{
			this.jumpTime = 0;

			if (this.altitude == 0)
			{
				this.altitude = 0.01f;
			}
		}
	}

	private void UpdateInteractions()
	{
		InteractibleElement closest = null;
		if (this.CanAct)
		{
			float shortestDistance = 1f;
			for (int i = 0; i < InteractibleElement.Instances.Count; i++)
			{
				InteractibleElement candidate = InteractibleElement.Instances[i];
				if (!candidate.IsInteractible)
				{
					continue;
				}

				Vector3 toCandidate = this.transform.position - candidate.transform.position;
				toCandidate.z = 0;

				float distance = toCandidate.magnitude;

				distance += Mathf.Abs(candidate.Altitude - this.altitude) / 2f;
				if (distance < shortestDistance)
				{
					shortestDistance = distance;
					closest = candidate;
				}
			}
		}

		if (closest != this.hoveredElement)
		{
			if (this.hoveredElement != null)
			{
				this.hoveredElement.Highlight(false);
			}

			this.hoveredElement = closest;

			if (this.hoveredElement != null)
			{
				this.hoveredElement.Highlight(true);
			}
		}

		if (this.hoveredElement != null && Input.GetKeyDown(KeyCode.E))
		{
			this.hoveredElement.Interact(this);
		}
	}

	public void Teleport(Vector3 position)
	{
		this.transform.position = position;
		this.Animator.SetBool("IsMoving", false);

		PlayerController.IsInDiningArea = !PlayerController.IsInDiningArea;
	}

	public void TryGrabIngredient(Ingredient ingredient)
	{
		if (this.HeldIngredients.Count >= this.HeldIngredientsSprites.Length)
		{
			if (ingredient == Ingredient.CompletedOrder)
			{
				this.HeldIngredients.RemoveAt(this.HeldIngredients.Count - 1);
			}
			else
			{
				return;
			}
		}

		this.HeldIngredientsSprites[this.HeldIngredients.Count].enabled = true;
		this.HeldIngredientsSprites[this.HeldIngredients.Count].sprite = GameManager.Instance.IngredientSprites[(int)ingredient];
		this.HeldIngredients.Add(ingredient);

		this.Animator.SetBool("IsOverburdened", this.HeldIngredients.Count >= this.HeldIngredientsSprites.Length);
	}

	public void PutIngredientOnBoard(int index)
	{
		Ingredient ingredient = this.HeldIngredients[index];
		this.IngredientsOnCraftingBoard.Add(ingredient);

		this.HeldIngredients.RemoveAt(index);
		for (int i = index; i < this.HeldIngredients.Count; i++)
		{
			this.HeldIngredientsSprites[i].sprite = this.HeldIngredientsSprites[i + 1].sprite;
		}

		this.HeldIngredientsSprites[this.HeldIngredients.Count].enabled = false;
	}

	public void ClearIngredients()
	{
		if (this.HeldIngredients.Contains(Ingredient.CompletedOrder))
		{
			this.IngredientsOnCraftingBoard.Clear();
			CraftingPhysicsManager.Instance.DestroyAllIngredients();
		}

		this.HeldIngredients.Clear();
		for (int i = 0; i < this.HeldIngredientsSprites.Length; i++)
		{
			this.HeldIngredientsSprites[i].enabled = false;
		}

		this.Animator.SetBool("IsOverburdened", false);
	}

	public void RemoveHeldCompletedOrderIFN()
	{
		int index = this.HeldIngredients.IndexOf(Ingredient.CompletedOrder);
		if (index >= 0)
		{
			this.HeldIngredientsSprites[index].enabled = false;
			this.HeldIngredients.RemoveAt(index);
		}
	}

	private void OnTriggerEnter2D(Collider2D collision)
	{
		if (!this.enabled)
		{
			return;
		}

		if (collision.CompareTag("Exit"))
		{
			RoomExit exit = collision.GetComponent<RoomExit>();
			exit.StartCoroutine(CameraManager.Instance.Teleport(this, exit));
			this.Animator.Play("Teleport", 1, 0f);
		}
	}
}
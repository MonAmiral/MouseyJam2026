using UnityEngine;

public class DayRecapInterface : MonoBehaviour
{
	public static DayRecapInterface Instance;

	public TMPro.TextMeshProUGUI SuccessLabel, FailureLabel, EarningsLabel, TipsLabel, TotalLabel;

	public TMPro.TextMeshProUGUI MouseyLabel;
	public RectTransform MouseyLabelContainer;

	public Animator Animator;

	private void Awake()
	{
		Instance = this;
	}

	public void Show()
	{
		this.Animator.Play("ShowResults");

		this.SuccessLabel.text = $"{GameManager.Instance.SuccessCount}";
		this.FailureLabel.text = $"{GameManager.Instance.FailureCount}";
		this.EarningsLabel.text = $"${GameManager.Instance.MoneyEarned.ToString("0.00")}";
		this.TipsLabel.text = $"${GameManager.Instance.TipsEarned.ToString("0.00")}";
		this.TotalLabel.text = $"${(GameManager.Instance.MoneyEarned+GameManager.Instance.TipsEarned).ToString("0.00")}";

		if (GameManager.Instance.SuccessCount == 0)
		{
			// D. Failed everything.
			this.MouseyLabel.text = $"WHAT THE HECK?! YOU MESSED IT ALL UP!!";
		}
		else if (GameManager.Instance.FailureCount > GameManager.Instance.SuccessCount)
		{
			// C. Failed more than succeeded.
			this.MouseyLabel.text = $"What was that? Pay attention, you've failed too much!";
		}
		else if (GameManager.Instance.FailureCount > 0)
		{
			// B. Failed a lil bit.
			this.MouseyLabel.text = $"Hmpf! Not TOO bad, I guess.";
		}
		else if (GameManager.Instance.SuccessCount > GameManager.Instance.TipsCount)
		{
			// A. Full success but not perfect.
			this.MouseyLabel.text = $"Good job! Everybody was happy.";
		}
		else
		{
			// S. Full success with everything perfect.
			this.MouseyLabel.text = $"Great job! We got so many tips today!";
		}

		this.MouseyLabelContainer.sizeDelta = new Vector2(this.MouseyLabelContainer.sizeDelta.x, this.MouseyLabel.preferredHeight + 60);
	}

	public void UI_GoToShop()
	{
		ShopInterface.Instance.ShowFromRecap();
	}
}
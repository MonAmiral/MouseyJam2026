using UnityEngine;

public class DayRecapInterface : MonoBehaviour
{
	public static DayRecapInterface Instance;

	public TMPro.TextMeshProUGUI SuccessLabel, FailureLabel, EarningsLabel, TipsLabel, TotalLabel;

	private void Awake()
	{
		Instance = this;
	}

	public void Show()
	{
		this.GetComponent<Animator>().Play("Show");
		GameInterface.Instance.DayEndCurtain.Play("Show");

		this.SuccessLabel.text = $"{GameManager.Instance.ClientsSuccessfullyServed}";
		this.FailureLabel.text = $"{GameManager.Instance.ClientsUnsuccessfullyServed}";
		this.EarningsLabel.text = $"${GameManager.Instance.MoneyEarned.ToString("0.00")}";
		this.TipsLabel.text = $"${GameManager.Instance.TipsEarned.ToString("0.00")}";
		this.TotalLabel.text = $"${(GameManager.Instance.MoneyEarned+GameManager.Instance.TipsEarned).ToString("0.00")}";
	}

	public void UI_GoToNextDay()
	{
		this.GetComponent<Animator>().Play("Hide");
		GameManager.Instance.UI_GoToNextDay();
	}
}
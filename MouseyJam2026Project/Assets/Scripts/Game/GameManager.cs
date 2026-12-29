using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameManager : MonoBehaviour
{
	public static GameManager Instance;

	public const int DAY_DURATION_SECONDS = 120;
	public const int DELAY_BETWEEN_CLIENTS = 30;

	public int CurrentDayNumber = 1;

	public float Money = 10;
	public AudioClip PayClip, TipClip;

	private void Awake()
	{
		Instance = this;
	}

	private void Start()
	{
		GameInterface.Instance.RefreshMoney();

		this.StartCoroutine(this.DoDay());
	}

	private IEnumerator DoDay()
	{
		TimeInterface.SetDay(this.CurrentDayNumber);
		TimeInterface.SetTime(0);

		yield return new WaitForSeconds(2);

		yield return this.ElapseTimeAndSpawnClients();

		yield return CustomersManager.Instance.WaitForClientsToLeave();

		PlayerController.Instance.enabled = false;
		GameInterface.Instance.ShowDayRecap();
	}

	private IEnumerator ElapseTimeAndSpawnClients()
	{
		float elapsedTime = 0f;
		float dayDuration = DAY_DURATION_SECONDS;

		float timeSinceLastCustomer = float.PositiveInfinity;
		float timeBetweenCustomers = DELAY_BETWEEN_CLIENTS;
		int customersBeforeUnique = Random.Range(1, 4);
		List<CustomerController> customerInstances = new List<CustomerController>();

		// Spawn customers regularly until time runs out and the door closes.
		while (elapsedTime < dayDuration)
		{
			elapsedTime += 1;
			TimeInterface.SetTime(elapsedTime / dayDuration);

			// Skip spawning a customer if one hasn't finished ordering. That'll prevent a lot of issues.
			timeSinceLastCustomer++;
			if (timeSinceLastCustomer >= timeBetweenCustomers)
			{
				if (CustomersManager.Instance.SpawnNewCustomer(customersBeforeUnique == 0) != null)
				{
					timeSinceLastCustomer = 0;
					customersBeforeUnique--;
				}
			}

			yield return new WaitForSeconds(1);
		}
	}

	public void EarnMoneyForOrder(CustomerOrder order, bool addTip)
	{
		float amount = order.GetValue();

		GameInterface.Instance.MoneyGain.Show(amount);
		this.Money += amount;
		GameInterface.Instance.RefreshMoney();

		AudioManager.Instance.PlaySound(this.PayClip);

		if (addTip)
		{
			this.StartCoroutine(this.GiveTip(amount * 0.1f));
		}
	}

	private IEnumerator GiveTip(float amount)
	{
		yield return new WaitForSeconds(1);

		GameInterface.Instance.TipGain.Show(amount);
		this.Money += amount;
		GameInterface.Instance.RefreshMoney();

		AudioManager.Instance.PlaySound(this.TipClip);
	}
}
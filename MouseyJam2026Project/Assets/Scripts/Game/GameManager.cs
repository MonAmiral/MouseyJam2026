using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GameManager : MonoBehaviour
{
	public static GameManager Instance;

	public int CurrentDayNumber = 1;

	public CustomerController CustomerPrefab;

	private void Awake()
	{
		Instance = this;
	}

	private void Start()
	{
		this.StartCoroutine(this.DoDay());

		OrdersInterface.RefreshAll();
	}

	private IEnumerator DoDay()
	{
		// Intro.
		yield return new WaitForSeconds(2);

		int numberOfClientsToday = 5;
		for (int clientIndex = 0; clientIndex < numberOfClientsToday; clientIndex++)
		{
			// Spawn the client.

			yield return new WaitForSeconds(10);
		}
	}
}
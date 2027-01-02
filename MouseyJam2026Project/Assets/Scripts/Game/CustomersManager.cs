using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CustomersManager : MonoBehaviour
{
	public static CustomersManager Instance;

	public List<CustomerController> CustomerPrefabs;
	public List<CustomerController> UniqueCustomerPrefabs;
	private List<CustomerController> unusedUniqueCustomerPrefabs = new List<CustomerController>();
	private List<CustomerController> customerInstances = new List<CustomerController>();

	private void Awake()
	{
		Instance = this;
	}

	public CustomerController SpawnNewCustomer(bool unique)
	{
		if (this.IsAnyCustomerStillOrdering())
		{
			return null;
		}

		if (DiningArea.Instance.WaitPositions.Count == 0)
		{
			return null;
		}

		CustomerController prefab;
		if (unique)
		{
			if (this.unusedUniqueCustomerPrefabs.Count == 0)
			{
				this.unusedUniqueCustomerPrefabs.AddRange(this.UniqueCustomerPrefabs);
			}

			prefab = this.unusedUniqueCustomerPrefabs[Random.Range(0, this.unusedUniqueCustomerPrefabs.Count)];
			this.unusedUniqueCustomerPrefabs.Remove(prefab);
		}
		else
		{
			List<CustomerController> prefabs = this.CustomerPrefabs;
			prefab = prefabs[Random.Range(0, prefabs.Count)];
		}

		CustomerController instance = GameObject.Instantiate(prefab, DiningArea.Instance.Entrance.position, Quaternion.identity, DiningArea.Instance.CustomersContainer);
		this.customerInstances.Add(instance);
		return instance;
	}

	public IEnumerator WaitForClientsToLeave()
	{
		bool stillHasClients;
		do
		{
			yield return new WaitForSeconds(1);

			stillHasClients = false;
			for (int i = 0; i < this.customerInstances.Count; i++)
			{
				if (this.customerInstances[i] != null)
				{
					stillHasClients = true;
					break;
				}
			}
		}
		while (stillHasClients);

		this.customerInstances.Clear();
	}

	public bool IsAnyCustomerStillOrdering()
	{
		if (this.customerInstances.Count == 0)
		{
			return false;
		}

		for (int i = 0; i < this.customerInstances.Count; i++)
		{
			if (this.customerInstances[i] != null && !this.customerInstances[i].HasOrdered)
			{
				return true;
			}
		}

		return false;
	}
}

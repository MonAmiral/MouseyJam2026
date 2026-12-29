using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DiningArea : MonoBehaviour
{
	public static DiningArea Instance;

	public Transform[] CounterPositions;
	public Transform[] WaitPositions;
	public Transform Entrance;
	public Transform PlayerSpawnPoint;
	public Transform CustomersContainer;

	private void Awake()
	{
		Instance = this;
	}

	public Vector3 PickOrderPosition()
	{
		float totalWeight = 0f;
		Vector3 position = Vector3.zero;

		for (int i = 0; i < this.CounterPositions.Length; i++)
		{
			float weight = Random.Range(0f, 1f);
			totalWeight += weight;
			position += weight * this.CounterPositions[i].position;
		}

		return position / totalWeight;
	}

	public Vector3 PickWaitPosition()
	{
		float totalWeight = 0f;
		Vector3 position = Vector3.zero;

		for (int i = 0; i < this.WaitPositions.Length; i++)
		{
			float weight = Random.Range(0f, 1f);
			totalWeight += weight;
			position += weight * this.WaitPositions[i].position;
		}

		return position / totalWeight;
	}
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DiningArea : MonoBehaviour
{
	public static DiningArea Instance;

	public Transform[] CounterPositions;
	public List<WaitPosition> WaitPositions;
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

	public WaitPosition PickWaitPosition()
	{
		int index = Random.Range(0, this.WaitPositions.Count);
		WaitPosition anchor = this.WaitPositions[index];
		this.WaitPositions.RemoveAt(index);
		return anchor;
	}
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CameraManager : MonoBehaviour
{
	public static CameraManager Instance;

	public AnimationCurve Curve;

	private void Start()
	{
		Instance = this;
	}

	public IEnumerator Teleport(PlayerController playerController, RoomExit exit)
	{
		playerController.CanAct = false;
		playerController.IsTeleporting = true;

		Vector3 startPosition = this.transform.position;
		bool hasTeleported = false;

		float elapsedTime = 0f;
		while (elapsedTime < 1f)
		{
			elapsedTime += Time.deltaTime;
			this.transform.position = Vector3.Lerp(startPosition, exit.RoomTransform.position, this.Curve.Evaluate(elapsedTime));

			if (!hasTeleported && elapsedTime > 0.5f)
			{
				hasTeleported = true;
				playerController.Teleport(exit.TeleportPosition.position);
			}

			yield return null;
		}

		this.transform.position = exit.RoomTransform.position;
		playerController.CanAct = true;
		playerController.IsTeleporting = false;
	}
}

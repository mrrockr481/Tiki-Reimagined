using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
public class LegController : MonoBehaviour
{
    [Header("Legs List")]
    [Tooltip("Assign all Leg components here. Auto-populated from children if left empty.")]
    [SerializeField] private List<Leg> legs = new List<Leg>();

    [Header("Ideal Foot Offset Around Body")]
    [Tooltip("Local horizontal offsets per leg. If empty or zero, legs arrange evenly around defaultOutwardRadius.")]
    [SerializeField] private List<Vector3> localFootOffsets = new List<Vector3>();
    [SerializeField] private float defaultOutwardRadius = 1.4f;
    [SerializeField] private float lookAheadMultiplier = 0.35f;

    [Header("Body Floor Alignment")]
    [Tooltip("Optional body/rig transform to keep aligned above average leg floor height.")]
    [SerializeField] private Transform bodyRig;
    [SerializeField] private bool alignBodyToAverageFloor = false;
    [SerializeField] private float bodyHeightAboveFloor = 0.6f;
    [SerializeField] private float bodyHeightSmoothSpeed = 10f;

    [Header("Stepping Coordination")]
    [Tooltip("Max legs allowed to step at the same time.")]
    [Min(1)]
    [SerializeField] private int maxSimultaneousSteppingLegs = 2;

    [SerializeField] private NavMeshAgent navMeshAgent;
    [SerializeField] private Rigidbody bodyRigidbody;

    private void Reset()
    {
        RefreshLegList();
        if (navMeshAgent == null)
            navMeshAgent = GetComponent<NavMeshAgent>();
        if (bodyRigidbody == null)
            bodyRigidbody = GetComponent<Rigidbody>();
    }

    private void Awake()
    {
        if (legs == null || legs.Count == 0)
            RefreshLegList();

        if (navMeshAgent == null)
            navMeshAgent = GetComponent<NavMeshAgent>();

        if (bodyRigidbody == null)
            bodyRigidbody = GetComponent<Rigidbody>();

        if (bodyRigidbody != null)
        {
            bodyRigidbody.isKinematic = true;
            bodyRigidbody.useGravity = false;
        }
    }

    [ContextMenu("Refresh Leg List From Children")]
    public void RefreshLegList()
    {
        legs = new List<Leg>(GetComponentsInChildren<Leg>(true));
    }

    private void LateUpdate()
    {
        if (legs == null || legs.Count == 0)
            return;

        int currentlyStepping = 0;
        for (int i = 0; i < legs.Count; i++)
        {
            if (legs[i] != null && legs[i].IsStepping)
                currentlyStepping++;
        }

        Vector3 velocityEstimate = Vector3.zero;
        if (navMeshAgent != null && navMeshAgent.isOnNavMesh)
            velocityEstimate = navMeshAgent.velocity;
        else if (bodyRigidbody != null && !bodyRigidbody.isKinematic)
            velocityEstimate = bodyRigidbody.velocity;

        float avgFloorY = 0f;
        int validFloorSamples = 0;

        for (int i = 0; i < legs.Count; i++)
        {
            Leg leg = legs[i];
            if (leg == null) continue;

            Vector3 localOffset = GetLocalOffsetForLeg(i, legs.Count);
            Vector3 idealAnchor = transform.TransformPoint(localOffset) + velocityEstimate * lookAheadMultiplier;

            bool canStep = !leg.IsStepping && currentlyStepping < Mathf.Max(1, maxSimultaneousSteppingLegs);
            leg.TickLeg(idealAnchor, canStep);

            if (leg.IsStepping)
                currentlyStepping++;

            avgFloorY += leg.CurrentFootWorldPos.y;
            validFloorSamples++;
        }

        if (alignBodyToAverageFloor && bodyRig != null && validFloorSamples > 0)
        {
            float targetY = (avgFloorY / validFloorSamples) + bodyHeightAboveFloor;
            Vector3 rigPos = bodyRig.position;
            rigPos.y = Mathf.Lerp(rigPos.y, targetY, 1f - Mathf.Exp(-Mathf.Max(1f, bodyHeightSmoothSpeed) * Time.deltaTime));
            bodyRig.position = rigPos;
        }
    }

    private Vector3 GetLocalOffsetForLeg(int index, int totalCount)
    {
        if (localFootOffsets != null && index < localFootOffsets.Count && localFootOffsets[index].sqrMagnitude > 0.001f)
        {
            return localFootOffsets[index];
        }

        float angle = (index / (float)Mathf.Max(1, totalCount)) * Mathf.PI * 2f;
        return new Vector3(Mathf.Cos(angle) * defaultOutwardRadius, 0f, Mathf.Sin(angle) * defaultOutwardRadius);
    }
}
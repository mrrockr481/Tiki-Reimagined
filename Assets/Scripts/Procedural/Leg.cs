using UnityEngine;

[DisallowMultipleComponent]
public class Leg : MonoBehaviour
{
    [Header("Animation Rigging IK Targets")]
    [Tooltip("Existing hip/shoulder bone or origin where this leg starts.")]
    [SerializeField] private Transform legRoot;
    [Tooltip("Existing IK Target transform used by TwoBoneIKConstraint / Rig.")]
    [SerializeField] private Transform footTarget;
    [Tooltip("Optional existing IK Hint (pole) transform. Left untouched unless assigned.")]
    [SerializeField] private Transform hintTarget;

    [Header("Closest Floor Raycast")]
    [Tooltip("How far down to search for the closest floor.")]
    [SerializeField] private float maxFloorSearchDistance = 25f;
    [Tooltip("Vertical offset added above the floor hit point.")]
    [SerializeField] private float floorSurfaceOffsetY = 0f;
    [Tooltip("Floor layers to raycast against. Leave at Nothing (0) to hit all non-self layers.")]
    [SerializeField] private LayerMask floorLayerMask = 0;

    [Header("Procedural Stepping")]
    [Tooltip("Horizontal drift before this leg steps to a new floor spot.")]
    [SerializeField] private float stepTriggerDistance = 0.75f;
    [Tooltip("Speed of each step cycle.")]
    [SerializeField] private float stepSpeed = 10f;
    [Tooltip("Arc lift height mid-step.")]
    [SerializeField] private float stepArcHeight = 0.35f;
    [Tooltip("Max reach distance from legRoot.")]
    [SerializeField] private float maxReachFromRoot = 6.5f;
    [Tooltip("Snap straight to floor if farther than this from legRoot.")]
    [SerializeField] private float maxTetherDriftBeforeSnap = 4.5f;

    [Header("Debug")]
    [SerializeField] private bool drawDebugRays = true;

    private Vector3 currentFootWorldPos;
    private Vector3 stepStartPos;
    private Vector3 stepTargetPos;
    private float stepProgress = 1f;
    private bool isStepping;
    private bool initialized;

    public Vector3 CurrentFootWorldPos => currentFootWorldPos;
    public bool IsStepping => isStepping;

    private void Awake()
    {
        if (legRoot == null)
            legRoot = transform;
    }

    private void Start()
    {
        InitializeOnFloor();
    }

    public void InitializeOnFloor()
    {
        Vector3 rootPos = legRoot != null ? legRoot.position : transform.position;
        Vector3 fallback = rootPos + Vector3.down * Mathf.Min(2f, maxFloorSearchDistance);
        Vector3 floorPt = FindClosestFloorPoint(rootPos, fallback);
        currentFootWorldPos = ClampToReach(rootPos, floorPt);
        stepStartPos = currentFootWorldPos;
        stepTargetPos = currentFootWorldPos;
        stepProgress = 1f;
        isStepping = false;
        initialized = true;
        ApplyFootTarget(currentFootWorldPos);
    }

    public Vector3 FindClosestFloorPoint(Vector3 fromPos, Vector3 fallbackPos)
    {
        float dist = Mathf.Max(0.2f, maxFloorSearchDistance);
        int mask = floorLayerMask.value == 0 ? ~0 : floorLayerMask.value;
        Vector3 rayOrigin = fromPos + Vector3.up * 1.0f;
        float rayLen = dist + 1.0f;

        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, rayLen, mask, QueryTriggerInteraction.Ignore);
        if (hits != null && hits.Length > 0)
        {
            float closestDist = float.MaxValue;
            Vector3 bestPoint = fallbackPos;
            bool found = false;

            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTr = hits[i].transform;
                if (hitTr == null) continue;
                if (hitTr == transform || hitTr.IsChildOf(transform.root)) continue;
                if (footTarget != null && (hitTr == footTarget || hitTr.IsChildOf(footTarget))) continue;
                if (hintTarget != null && (hitTr == hintTarget || hitTr.IsChildOf(hintTarget))) continue;

                if (hits[i].distance < closestDist)
                {
                    closestDist = hits[i].distance;
                    bestPoint = hits[i].point + Vector3.up * floorSurfaceOffsetY;
                    found = true;
                }
            }

            if (found)
                return bestPoint;
        }

        return fallbackPos;
    }

    public void TickLeg(Vector3 idealGroundAnchor, bool canStartNewStep)
    {
        if (!initialized)
            InitializeOnFloor();

        Vector3 rootPos = legRoot != null ? legRoot.position : transform.position;
        Vector3 desiredFloorPos = FindClosestFloorPoint(idealGroundAnchor, idealGroundAnchor);
        desiredFloorPos = ClampToReach(rootPos, desiredFloorPos);

        if (drawDebugRays)
        {
            Debug.DrawLine(rootPos, desiredFloorPos, isStepping ? Color.yellow : Color.green);
        }

        float driftFromRoot = Vector3.Distance(rootPos, currentFootWorldPos);
        if (driftFromRoot > maxTetherDriftBeforeSnap)
        {
            currentFootWorldPos = desiredFloorPos;
            stepStartPos = desiredFloorPos;
            stepTargetPos = desiredFloorPos;
            stepProgress = 1f;
            isStepping = false;
            ApplyFootTarget(currentFootWorldPos);
            return;
        }

        float horizontalError = Vector3.Distance(
            new Vector3(currentFootWorldPos.x, 0f, currentFootWorldPos.z),
            new Vector3(desiredFloorPos.x, 0f, desiredFloorPos.z)
        );

        float verticalFloorError = Mathf.Abs(currentFootWorldPos.y - desiredFloorPos.y);

        if (!isStepping && canStartNewStep && (horizontalError >= stepTriggerDistance || verticalFloorError > 0.35f))
        {
            stepStartPos = currentFootWorldPos;
            stepTargetPos = desiredFloorPos;
            stepProgress = 0f;
            isStepping = true;
        }

        if (isStepping)
        {
            stepTargetPos = ClampToReach(rootPos, FindClosestFloorPoint(stepTargetPos, desiredFloorPos));

            stepProgress += Time.deltaTime * Mathf.Max(0.5f, stepSpeed);
            float t = Mathf.Clamp01(stepProgress);
            float smoothT = t * t * (3f - 2f * t);

            Vector3 flatPos = Vector3.Lerp(
                new Vector3(stepStartPos.x, 0f, stepStartPos.z),
                new Vector3(stepTargetPos.x, 0f, stepTargetPos.z),
                smoothT
            );
            float baseY = Mathf.Lerp(stepStartPos.y, stepTargetPos.y, smoothT);
            float arcY = Mathf.Sin(t * Mathf.PI) * stepArcHeight;

            currentFootWorldPos = new Vector3(flatPos.x, baseY + arcY, flatPos.z);

            if (t >= 1f)
            {
                currentFootWorldPos = stepTargetPos;
                isStepping = false;
            }
        }
        else
        {
            Vector3 plantedFloor = FindClosestFloorPoint(currentFootWorldPos, currentFootWorldPos);
            currentFootWorldPos = ClampToReach(rootPos, plantedFloor);
        }

        ApplyFootTarget(currentFootWorldPos);
    }

    private Vector3 ClampToReach(Vector3 rootPos, Vector3 targetPos)
    {
        if (maxReachFromRoot <= 0.05f)
            return targetPos;

        Vector3 offset = targetPos - rootPos;
        if (offset.magnitude > maxReachFromRoot)
        {
            return rootPos + offset.normalized * maxReachFromRoot;
        }
        return targetPos;
    }

    private void ApplyFootTarget(Vector3 worldPos)
    {
        if (footTarget != null)
        {
            footTarget.position = worldPos;
        }
    }
}
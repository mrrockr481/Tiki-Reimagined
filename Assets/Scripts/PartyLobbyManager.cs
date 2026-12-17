using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Pun;
using Photon.Realtime;
using ExitGames.Client.Photon;

[Serializable]
public class LobbyFriendListSave
{
    public List<string> friends = new List<string>();
}

public class PartyLobbyManager : MonoBehaviourPunCallbacks
{
    private const string PropPartyName = "p_name";
    private const string PropPartyNumber = "p_num";
    private const string PropPassword = "p_pass";
    private const string PropVoiceEnabled = "p_voice";
    private const string PropTargetScene = "p_scene";
    private const string PropPrivateRoomName = "p_priv_room";
    private const string PropStarted = "p_started";

    private const string PrefFriendsKey = "PartyLobby_FriendsListJson";

    [Header("Your UI Parent & Style Reference")]
    [Tooltip("Drag your UI parent here (like Canvas or PlayMenu).")]
    [SerializeField] private Transform uiRoot;
    [Tooltip("Optional: drag your existing 'AVAILABLE LOBBIES' box here so panels/rows match its exact look.")]
    [SerializeField] private RectTransform referenceLobbyBox;
    [SerializeField] private bool autoSetupOnAwake = true;
    [SerializeField] private float canvasEdgePadding = 20f;
    [SerializeField] private float panelGap = 16f;

    [Header("Create Party & Settings")]
    [SerializeField] private TMP_InputField partyNameInput;
    [SerializeField] private TMP_InputField passwordInput;
    [SerializeField] private Slider maxPlayersSlider;
    [SerializeField] private TMP_Text maxPlayersValueText;
    [SerializeField] private Toggle allowVoiceToggle;
    [SerializeField] private Toggle hideFromPublicListToggle;
    [SerializeField] private TMP_Dropdown sceneDropdown;
    [SerializeField] private string[] availableGameplayScenes = { "GameScene" };
    [SerializeField] private Button createPartyButton;
    [SerializeField] private Button startPartyButton;
    [SerializeField] private Button refreshLobbiesButton;

    [Header("Friends List Inside Party Lobby")]
    [SerializeField] private TMP_InputField addFriendInput;
    [SerializeField] private Button addFriendButton;
    [SerializeField] private Transform friendsListContent;
    [SerializeField] private GameObject friendRowTemplate;
    [SerializeField] private TMP_InputField joinByPartyNumberInput;
    [SerializeField] private Button joinByPartyNumberButton;

    [Header("Toggle Objects When Create Is Clicked")]
    [SerializeField] private GameObject[] disableOnCreateObjects;
    [SerializeField] private GameObject[] enableOnCreateObjects;

    [Header("Join Password Prompt (Optional)")]
    [SerializeField] private GameObject joinPasswordModal;
    [SerializeField] private TMP_Text joinModalTitleText;
    [SerializeField] private TMP_InputField joinModalPasswordInput;
    [SerializeField] private Button confirmJoinPasswordButton;
    [SerializeField] private Button cancelJoinPasswordButton;

    [Header("Available Lobbies Area")]
    [SerializeField] private Transform lobbyListContent;
    [SerializeField] private GameObject lobbyRowTemplate;

    [Header("Status & Party Number Info")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text currentPartyInfoText;

    private readonly List<RoomInfo> cachedRoomList = new List<RoomInfo>();
    private readonly List<GameObject> spawnedRows = new List<GameObject>();
    private readonly List<string> savedFriends = new List<string>();
    private readonly List<GameObject> spawnedFriendRows = new List<GameObject>();
    private string pendingJoinRoomName = "";
    private bool isStartingParty;
    private bool isInCreatedPartyState;

    private Color refBgColor = new Color(0.15f, 0.17f, 0.24f, 0.55f);
    private Color refAccentColor = new Color(0.25f, 0.48f, 0.85f, 0.90f);
    private Color refTextColor = new Color(0.88f, 0.38f, 0.38f, 1f);
    private TMP_FontAsset refFont;
    private float refFontSize = 15f;

    private void Awake()
    {
        if (uiRoot == null)
            uiRoot = transform;

        PhotonNetwork.AutomaticallySyncScene = true;

        LoadFriendsList();

        if (autoSetupOnAwake)
            SetupFromYourStyle(uiRoot);

        ConfigureControls();
        ApplyPartyCreatedState(PhotonNetwork.InRoom);
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        RebuildFriendsListUI();
    }

    public override void OnEnable()
    {
        base.OnEnable();

        if (uiRoot == null)
            uiRoot = transform;

        LoadFriendsList();

        if (autoSetupOnAwake)
            SetupFromYourStyle(uiRoot);

        if (PhotonNetwork.IsConnected && !PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
            PhotonNetwork.JoinLobby();

        ApplyPartyCreatedState(PhotonNetwork.InRoom || isInCreatedPartyState);
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        RebuildLobbyListUI();
        RebuildFriendsListUI();
    }

    [ContextMenu("Match My UI Style Now")]
    public void SetupFromYourStyleEditorOrRuntime()
    {
        if (uiRoot == null)
            uiRoot = transform;

        SetupFromYourStyle(uiRoot);
        ConfigureControls();
        RebuildFriendsListUI();
    }

    public void SetupFromYourStyle(Transform root)
    {
        if (root == null) return;

        DetectReferenceBoxAndStyle(root);

        Canvas canvas = root.GetComponentInParent<Canvas>();
        RectTransform canvasRt = canvas != null ? canvas.GetComponent<RectTransform>() : root.GetComponent<RectTransform>();
        float availW = canvasRt != null ? Mathf.Max(320f, canvasRt.rect.width - (canvasEdgePadding * 2f)) : 680f;
        float availH = canvasRt != null ? Mathf.Max(220f, canvasRt.rect.height - (canvasEdgePadding * 2f)) : 360f;

        float boxW = Mathf.Clamp((availW - panelGap) * 0.46f, 220f, 380f);
        float boxH = Mathf.Clamp(availH * 0.72f, 220f, 360f);

        float leftX = -((boxW * 0.5f) + (panelGap * 0.5f));
        float rightX = ((boxW * 0.5f) + (panelGap * 0.5f));
        float centerY = 10f;

        Transform hostParent = referenceLobbyBox != null && referenceLobbyBox.parent != null
            ? referenceLobbyBox.parent
            : root;

        RectTransform lobbyBox = referenceLobbyBox;
        if (lobbyBox == null)
        {
            lobbyBox = CreateStyledBox(hostParent, "AvailableLobbiesBox", new Vector2(boxW, boxH), new Vector2(leftX, centerY));
            referenceLobbyBox = lobbyBox;
        }
        else
        {
            lobbyBox.sizeDelta = new Vector2(boxW, boxH);
            lobbyBox.anchoredPosition = new Vector2(leftX, centerY);
        }

        RectTransform controlsBox = FindExistingControlsBox(hostParent, lobbyBox);
        if (controlsBox == null)
            controlsBox = CreateStyledBox(hostParent, "PartyControlsBox", new Vector2(boxW, boxH), new Vector2(rightX, centerY));
        else
        {
            controlsBox.sizeDelta = new Vector2(boxW, boxH);
            controlsBox.anchoredPosition = new Vector2(rightX, centerY);
        }

        ClampRectToCanvas(lobbyBox, canvasRt, canvasEdgePadding);
        ClampRectToCanvas(controlsBox, canvasRt, canvasEdgePadding);

        if (lobbyListContent == null)
        {
            ScrollRect sr = lobbyBox.GetComponentInChildren<ScrollRect>(true);
            if (sr != null && sr.content != null)
                lobbyListContent = sr.content;
        }

        if (lobbyListContent == null)
        {
            GameObject listObj = new GameObject("LobbyListContent", typeof(RectTransform));
            listObj.transform.SetParent(lobbyBox, false);
            RectTransform lrt = listObj.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.06f, 0.18f);
            lrt.anchorMax = new Vector2(0.94f, 0.78f);
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            lobbyListContent = listObj.transform;
        }

        VerticalLayoutGroup vlg = lobbyListContent.GetComponent<VerticalLayoutGroup>();
        if (vlg == null)
            vlg = lobbyListContent.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.childControlHeight = false;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth = true;
        vlg.childForceExpandWidth = true;

        ContentSizeFitter csf = lobbyListContent.GetComponent<ContentSizeFitter>();
        if (csf == null)
            csf = lobbyListContent.gameObject.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        if (lobbyRowTemplate == null)
        {
            GameObject row = new GameObject("LobbyRowTemplate", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(lobbyListContent, false);
            row.GetComponent<Image>().color = refBgColor;

            HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(8, 8, 4, 4);
            hlg.spacing = 6f;
            hlg.childAlignment = TextAnchor.MiddleCenter;

            LayoutElement rowLe = row.AddComponent<LayoutElement>();
            rowLe.preferredHeight = 28f;
            rowLe.minHeight = 28f;

            TMP_Text info = MakeStyledText(row.transform, "RowText", "Party | #000000 | 1/8", refFontSize);
            info.alignment = TextAlignmentOptions.Left;
            LayoutElement infoLe = info.gameObject.AddComponent<LayoutElement>();
            infoLe.flexibleWidth = 1f;
            infoLe.preferredHeight = 20f;

            GameObject joinGo = new GameObject("JoinBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            joinGo.transform.SetParent(row.transform, false);
            joinGo.GetComponent<Image>().color = refAccentColor;
            LayoutElement joinLe = joinGo.AddComponent<LayoutElement>();
            joinLe.preferredWidth = 56f;
            joinLe.preferredHeight = 20f;

            TMP_Text joinTxt = MakeStyledText(joinGo.transform, "JoinText", "Join", Mathf.Max(10f, refFontSize - 1f));
            joinTxt.rectTransform.anchorMin = Vector2.zero;
            joinTxt.rectTransform.anchorMax = Vector2.one;
            joinTxt.rectTransform.offsetMin = Vector2.zero;
            joinTxt.rectTransform.offsetMax = Vector2.zero;

            lobbyRowTemplate = row;
            lobbyRowTemplate.SetActive(false);
        }

        float w = Mathf.Max(160f, controlsBox.rect.width - 24f);
        float h = 25f;
        float step = 30f;
        float top = (controlsBox.rect.height * 0.5f) - 24f;

        if (partyNameInput == null)
            partyNameInput = FindByNameContains<TMP_InputField>(root, "party", "name", "lobby");
        if (partyNameInput == null)
            partyNameInput = MakeInput(controlsBox, "PartyNameInput", "Party Name...", w, h, new Vector2(0f, top));

        if (passwordInput == null)
            passwordInput = FindByNameContains<TMP_InputField>(root, "pass", "pwd");
        if (passwordInput == null)
            passwordInput = MakeInput(controlsBox, "PasswordInput", "Password (Optional)...", w, h, new Vector2(0f, top - step));

        if (maxPlayersSlider == null)
            maxPlayersSlider = FindByNameContains<Slider>(root, "max", "player", "size", "slider");
        if (maxPlayersSlider == null)
            maxPlayersSlider = MakeSlider(controlsBox, "MaxPlayersSlider", w, 16f, new Vector2(0f, top - (step * 2f)));

        if (maxPlayersValueText == null)
            maxPlayersValueText = FindByNameContains<TMP_Text>(root, "max", "count", "size", "value");
        if (maxPlayersValueText == null)
            maxPlayersValueText = MakeStyledText(controlsBox, "MaxPlayersText", "Max Players: 8", refFontSize, w, 18f, new Vector2(0f, top - (step * 2.65f)));

        if (allowVoiceToggle == null)
            allowVoiceToggle = FindByNameContains<Toggle>(root, "voice", "mic");
        if (allowVoiceToggle == null)
            allowVoiceToggle = MakeToggle(controlsBox, "VoiceToggle", "Voice", true, w * 0.48f, 20f, new Vector2(-w * 0.24f, top - (step * 3.3f)));

        if (hideFromPublicListToggle == null)
            hideFromPublicListToggle = FindByNameContains<Toggle>(root, "private", "hide", "public");
        if (hideFromPublicListToggle == null)
            hideFromPublicListToggle = MakeToggle(controlsBox, "HideToggle", "Private", false, w * 0.48f, 20f, new Vector2(w * 0.24f, top - (step * 3.3f)));

        if (sceneDropdown == null)
            sceneDropdown = FindByNameContains<TMP_Dropdown>(root, "scene", "map", "mode");
        if (sceneDropdown == null)
            sceneDropdown = MakeDropdown(controlsBox, "SceneDropdown", w, h, new Vector2(0f, top - (step * 4.0f)));

        float halfBtnW = Mathf.Max(72f, (w - 10f) * 0.5f);
        float btnY = top - (step * 4.85f);

        if (createPartyButton == null)
            createPartyButton = FindByNameContains<Button>(root, "create", "host", "make");
        if (createPartyButton == null)
            createPartyButton = MakeButton(controlsBox, "CreateBtn", "Create", halfBtnW, 25f, new Vector2(-(halfBtnW * 0.5f + 5f), btnY));

        if (startPartyButton == null)
            startPartyButton = FindByNameContains<Button>(root, "start", "play", "launch");
        if (startPartyButton == null)
            startPartyButton = MakeButton(controlsBox, "StartBtn", "Start", halfBtnW, 25f, new Vector2((halfBtnW * 0.5f + 5f), btnY));

        if (currentPartyInfoText == null)
            currentPartyInfoText = FindByNameContains<TMP_Text>(root, "partynumber", "code", "currentparty", "room");
        if (currentPartyInfoText == null)
            currentPartyInfoText = MakeStyledText(lobbyBox, "CurrentPartyText", "Party #: None", refFontSize, w, 18f, new Vector2(0f, (lobbyBox.rect.height * 0.5f) - 16f));

        if (refreshLobbiesButton == null)
            refreshLobbiesButton = FindByNameContains<Button>(root, "refresh", "reload");
        if (refreshLobbiesButton == null)
            refreshLobbiesButton = MakeButton(lobbyBox, "RefreshBtn", "Refresh", Mathf.Min(110f, w * 0.5f), 23f, new Vector2(0f, -(lobbyBox.rect.height * 0.5f) + 18f));

        if (statusText == null)
            statusText = FindByNameContains<TMP_Text>(root, "status", "error", "info");
        if (statusText == null)
            statusText = MakeStyledText(controlsBox, "StatusText", "Ready", refFontSize, w, 18f, new Vector2(0f, -(controlsBox.rect.height * 0.5f) + 16f));

        SetupFriendsListUI(root, hostParent, canvasRt, controlsBox, lobbyBox);
    }

    private void SetupFriendsListUI(
        Transform root,
        Transform hostParent,
        RectTransform canvasRt,
        RectTransform controlsBox,
        RectTransform lobbyBox)
    {
        if (addFriendInput == null)
            addFriendInput = FindByNameContains<TMP_InputField>(root, "friend");

        if (addFriendButton == null)
            addFriendButton = FindByNameContains<Button>(root, "addfriend", "friendbtn", "friend");

        if (friendsListContent == null)
            friendsListContent = FindContainerByNameContains(root, "friendslist", "friendscontent", "friends");

        if (friendRowTemplate == null && friendsListContent != null && friendsListContent.childCount > 0)
        {
            for (int i = 0; i < friendsListContent.childCount; i++)
            {
                Transform child = friendsListContent.GetChild(i);
                if (child != null && child.GetComponentInChildren<TMP_Text>(true) != null)
                {
                    friendRowTemplate = child.gameObject;
                    break;
                }
            }
        }

        if (friendsListContent == null)
        {
            float boxW = Mathf.Clamp(controlsBox.rect.width, 220f, 320f);
            float boxH = Mathf.Clamp(controlsBox.rect.height * 0.65f, 150f, 240f);
            float posX = controlsBox.anchoredPosition.x + (controlsBox.rect.width * 0.5f) + (boxW * 0.5f) + panelGap;
            float posY = controlsBox.anchoredPosition.y;

            RectTransform friendsBox = CreateStyledBox(hostParent, "FriendsListBox", new Vector2(boxW, boxH), new Vector2(posX, posY));
            ClampRectToCanvas(friendsBox, canvasRt, canvasEdgePadding);

            float fw = Mathf.Max(140f, friendsBox.rect.width - 20f);
            float fTop = (friendsBox.rect.height * 0.5f) - 18f;

            MakeStyledText(friendsBox, "FriendsTitle", "Friends", refFontSize, fw, 16f, new Vector2(0f, fTop));

            float addW = Mathf.Max(52f, fw * 0.34f);
            float inpW = Mathf.Max(76f, fw - addW - 6f);
            float rowY = fTop - 24f;

            if (addFriendInput == null)
                addFriendInput = MakeInput(friendsBox, "AddFriendInput", "Friend name...", inpW, 22f, new Vector2(-(addW * 0.5f + 3f), rowY));

            if (addFriendButton == null)
                addFriendButton = MakeButton(friendsBox, "AddFriendBtn", "Add", addW, 22f, new Vector2((inpW * 0.5f + 3f), rowY));

            GameObject listGo = new GameObject("FriendsListContent", typeof(RectTransform));
            listGo.transform.SetParent(friendsBox, false);
            RectTransform lrt = listGo.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0.06f, 0.10f);
            lrt.anchorMax = new Vector2(0.94f, 0.72f);
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            friendsListContent = listGo.transform;
        }

        if (friendsListContent != null)
        {
            VerticalLayoutGroup fvlg = friendsListContent.GetComponent<VerticalLayoutGroup>();
            if (fvlg == null)
                fvlg = friendsListContent.gameObject.AddComponent<VerticalLayoutGroup>();
            fvlg.spacing = 4f;
            fvlg.childControlHeight = false;
            fvlg.childForceExpandHeight = false;
            fvlg.childControlWidth = true;
            fvlg.childForceExpandWidth = true;

            ContentSizeFitter fcsf = friendsListContent.GetComponent<ContentSizeFitter>();
            if (fcsf == null)
                fcsf = friendsListContent.gameObject.AddComponent<ContentSizeFitter>();
            fcsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        if (friendRowTemplate == null && friendsListContent != null)
        {
            GameObject fRow = new GameObject("FriendRowTemplate", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            fRow.transform.SetParent(friendsListContent, false);
            fRow.GetComponent<Image>().color = refBgColor;

            HorizontalLayoutGroup hlg = fRow.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 3, 3);
            hlg.spacing = 4f;
            hlg.childAlignment = TextAnchor.MiddleCenter;

            LayoutElement rowLe = fRow.AddComponent<LayoutElement>();
            rowLe.preferredHeight = 24f;
            rowLe.minHeight = 24f;

            TMP_Text fLabel = MakeStyledText(fRow.transform, "FriendNameText", "FriendName", refFontSize);
            fLabel.alignment = TextAlignmentOptions.Left;
            LayoutElement lblLe = fLabel.gameObject.AddComponent<LayoutElement>();
            lblLe.flexibleWidth = 1f;
            lblLe.preferredHeight = 18f;

            GameObject invGo = new GameObject("InviteBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            invGo.transform.SetParent(fRow.transform, false);
            invGo.GetComponent<Image>().color = refAccentColor;
            LayoutElement invLe = invGo.AddComponent<LayoutElement>();
            invLe.preferredWidth = 46f;
            invLe.preferredHeight = 18f;
            TMP_Text invTxt = MakeStyledText(invGo.transform, "InviteText", "Invite", Mathf.Max(9f, refFontSize - 1f));
            invTxt.rectTransform.anchorMin = Vector2.zero;
            invTxt.rectTransform.anchorMax = Vector2.one;
            invTxt.rectTransform.offsetMin = Vector2.zero;
            invTxt.rectTransform.offsetMax = Vector2.zero;

            GameObject remGo = new GameObject("RemoveBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            remGo.transform.SetParent(fRow.transform, false);
            remGo.GetComponent<Image>().color = refBgColor;
            LayoutElement remLe = remGo.AddComponent<LayoutElement>();
            remLe.preferredWidth = 22f;
            remLe.preferredHeight = 18f;
            TMP_Text remTxt = MakeStyledText(remGo.transform, "RemoveText", "X", Mathf.Max(9f, refFontSize - 1f));
            remTxt.rectTransform.anchorMin = Vector2.zero;
            remTxt.rectTransform.anchorMax = Vector2.one;
            remTxt.rectTransform.offsetMin = Vector2.zero;
            remTxt.rectTransform.offsetMax = Vector2.zero;

            friendRowTemplate = fRow;
            friendRowTemplate.SetActive(false);
        }
        else if (friendRowTemplate != null)
        {
            friendRowTemplate.SetActive(false);
        }
    }

    private Transform FindContainerByNameContains(Transform root, params string[] keywords)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == root) continue;
            string n = all[i].gameObject.name.ToLowerInvariant();
            for (int k = 0; k < keywords.Length; k++)
            {
                if (n.Contains(keywords[k]))
                    return all[i];
            }
        }
        return null;
    }

    private void DetectReferenceBoxAndStyle(Transform root)
    {
        TMP_Text[] allTexts = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < allTexts.Length; i++)
        {
            if (refFont == null && allTexts[i].font != null)
                refFont = allTexts[i].font;

            string t = allTexts[i].text.ToLowerInvariant();
            if (t.Contains("available") || t.Contains("lobb"))
            {
                if (allTexts[i].color.a > 0.05f)
                    refTextColor = allTexts[i].color;
                if (allTexts[i].fontSize > 1f)
                    refFontSize = Mathf.Clamp(allTexts[i].fontSize, 11f, 20f);

                if (referenceLobbyBox == null && allTexts[i].transform.parent != null)
                {
                    RectTransform parentRt = allTexts[i].transform.parent.GetComponent<RectTransform>();
                    if (parentRt != null && parentRt != root.GetComponent<RectTransform>())
                        referenceLobbyBox = parentRt;
                }
            }
        }

        if (referenceLobbyBox != null)
        {
            Image boxImg = referenceLobbyBox.GetComponent<Image>();
            if (boxImg != null && boxImg.color.a > 0.01f)
                refBgColor = boxImg.color;
        }
        else
        {
            Image[] imgs = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < imgs.Length; i++)
            {
                if (imgs[i].transform != root && imgs[i].color.a > 0.02f)
                {
                    refBgColor = imgs[i].color;
                    break;
                }
            }
        }
    }

    private RectTransform FindExistingControlsBox(Transform parent, RectTransform exclude)
    {
        Image[] imgs = parent.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < imgs.Length; i++)
        {
            RectTransform rt = imgs[i].GetComponent<RectTransform>();
            if (rt == null || rt == exclude || rt.gameObject == lobbyRowTemplate || rt.gameObject == friendRowTemplate) continue;
            string n = rt.gameObject.name.ToLowerInvariant();
            if (n.Contains("partycontrols") || n.Contains("createparty") || n.Contains("control"))
                return rt;
        }
        return null;
    }

    private RectTransform CreateStyledBox(Transform parent, string objName, Vector2 size, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        go.GetComponent<Image>().color = refBgColor;
        return rt;
    }

    private void ClampRectToCanvas(RectTransform rt, RectTransform cRt, float pad)
    {
        if (rt == null || cRt == null) return;

        float maxW = Mathf.Max(140f, cRt.rect.width - (pad * 2f));
        float maxH = Mathf.Max(140f, cRt.rect.height - (pad * 2f));

        Vector2 sz = rt.sizeDelta;
        if (sz.x > maxW) sz.x = maxW;
        if (sz.y > maxH) sz.y = maxH;
        rt.sizeDelta = sz;

        float limX = Mathf.Max(0f, (cRt.rect.width * 0.5f) - pad - (rt.rect.width * 0.5f));
        float limY = Mathf.Max(0f, (cRt.rect.height * 0.5f) - pad - (rt.rect.height * 0.5f));

        Vector2 p = rt.anchoredPosition;
        p.x = Mathf.Clamp(p.x, -limX, limX);
        p.y = Mathf.Clamp(p.y, -limY, limY);
        rt.anchoredPosition = p;
    }

    private TMP_Text MakeStyledText(Transform parent, string objName, string textValue, float fontSize, float w = 180f, float h = 18f, Vector2? pos = null)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (refFont != null) tmp.font = refFont;
        tmp.text = textValue;
        tmp.color = refTextColor;
        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 9f;
        tmp.fontSizeMax = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;

        if (pos.HasValue)
        {
            tmp.rectTransform.sizeDelta = new Vector2(w, h);
            tmp.rectTransform.anchoredPosition = pos.Value;
        }
        return tmp;
    }

    private TMP_InputField MakeInput(Transform parent, string objName, string placeholder, float w, float h, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = pos;
        go.GetComponent<Image>().color = refBgColor;

        TMP_Text txt = MakeStyledText(go.transform, "Text", "", refFontSize);
        txt.alignment = TextAlignmentOptions.Left;
        txt.rectTransform.anchorMin = Vector2.zero;
        txt.rectTransform.anchorMax = Vector2.one;
        txt.rectTransform.offsetMin = new Vector2(8f, 2f);
        txt.rectTransform.offsetMax = new Vector2(-8f, -2f);

        TMP_Text ph = MakeStyledText(go.transform, "Placeholder", placeholder, refFontSize);
        ph.alignment = TextAlignmentOptions.Left;
        ph.color = new Color(refTextColor.r, refTextColor.g, refTextColor.b, 0.55f);
        ph.rectTransform.anchorMin = Vector2.zero;
        ph.rectTransform.anchorMax = Vector2.one;
        ph.rectTransform.offsetMin = new Vector2(8f, 2f);
        ph.rectTransform.offsetMax = new Vector2(-8f, -2f);

        TMP_InputField inp = go.GetComponent<TMP_InputField>();
        inp.textComponent = txt;
        inp.placeholder = ph;
        return inp;
    }

    private Slider MakeSlider(Transform parent, string objName, float w, float h, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = pos;

        GameObject bg = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(go.transform, false);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.3f);
        bgRt.anchorMax = new Vector2(1f, 0.7f);
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        bg.GetComponent<Image>().color = refBgColor;

        GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        RectTransform faRt = fillArea.GetComponent<RectTransform>();
        faRt.anchorMin = new Vector2(0f, 0.3f);
        faRt.anchorMax = new Vector2(1f, 0.7f);
        faRt.offsetMin = Vector2.zero;
        faRt.offsetMax = Vector2.zero;

        GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fRt = fill.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;
        fill.GetComponent<Image>().color = refAccentColor;

        GameObject handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        RectTransform haRt = handleArea.GetComponent<RectTransform>();
        haRt.anchorMin = Vector2.zero;
        haRt.anchorMax = Vector2.one;
        haRt.offsetMin = Vector2.zero;
        haRt.offsetMax = Vector2.zero;

        GameObject handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handle.transform.SetParent(handleArea.transform, false);
        RectTransform hRt = handle.GetComponent<RectTransform>();
        hRt.sizeDelta = new Vector2(12f, h);
        handle.GetComponent<Image>().color = refTextColor;

        Slider s = go.GetComponent<Slider>();
        s.fillRect = fRt;
        s.handleRect = hRt;
        s.targetGraphic = handle.GetComponent<Image>();
        s.minValue = 2f;
        s.maxValue = 16f;
        s.wholeNumbers = true;
        s.value = 8f;
        return s;
    }

    private Toggle MakeToggle(Transform parent, string objName, string label, bool defVal, float w, float h, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Toggle));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = pos;

        float box = 15f;
        GameObject bg = new GameObject("Box", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(go.transform, false);
        RectTransform bgRt = bg.GetComponent<RectTransform>();
        bgRt.sizeDelta = new Vector2(box, box);
        bgRt.anchoredPosition = new Vector2(-(w * 0.5f) + (box * 0.5f) + 2f, 0f);
        bg.GetComponent<Image>().color = refBgColor;

        GameObject chk = new GameObject("Check", typeof(RectTransform), typeof(Image));
        chk.transform.SetParent(bg.transform, false);
        RectTransform chkRt = chk.GetComponent<RectTransform>();
        chkRt.anchorMin = new Vector2(0.2f, 0.2f);
        chkRt.anchorMax = new Vector2(0.8f, 0.8f);
        chkRt.offsetMin = Vector2.zero;
        chkRt.offsetMax = Vector2.zero;
        chk.GetComponent<Image>().color = refAccentColor;

        TMP_Text lbl = MakeStyledText(go.transform, "Label", label, refFontSize, Mathf.Max(42f, w - box - 8f), h, new Vector2((box * 0.5f) + 4f, 0f));
        lbl.alignment = TextAlignmentOptions.Left;

        Toggle t = go.GetComponent<Toggle>();
        t.graphic = chk.GetComponent<Image>();
        t.targetGraphic = bg.GetComponent<Image>();
        t.isOn = defVal;
        return t;
    }

    private TMP_Dropdown MakeDropdown(Transform parent, string objName, float w, float h, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(TMP_Dropdown));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = pos;
        go.GetComponent<Image>().color = refBgColor;

        TMP_Text cap = MakeStyledText(go.transform, "Label", "GameScene", refFontSize);
        cap.alignment = TextAlignmentOptions.Left;
        cap.rectTransform.anchorMin = Vector2.zero;
        cap.rectTransform.anchorMax = Vector2.one;
        cap.rectTransform.offsetMin = new Vector2(8f, 2f);
        cap.rectTransform.offsetMax = new Vector2(-18f, -2f);

        TMP_Dropdown dd = go.GetComponent<TMP_Dropdown>();
        dd.captionText = cap;
        return dd;
    }

    private Button MakeButton(Transform parent, string objName, string label, float w, float h, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = pos;

        Image img = go.GetComponent<Image>();
        img.color = refAccentColor;

        TMP_Text txt = MakeStyledText(go.transform, "Text", label, refFontSize);
        txt.rectTransform.anchorMin = Vector2.zero;
        txt.rectTransform.anchorMax = Vector2.one;
        txt.rectTransform.offsetMin = Vector2.zero;
        txt.rectTransform.offsetMax = Vector2.zero;

        Button b = go.GetComponent<Button>();
        b.targetGraphic = img;
        return b;
    }

    private T FindByNameContains<T>(Transform root, params string[] keywords) where T : Component
    {
        T[] all = root.GetComponentsInChildren<T>(true);
        for (int i = 0; i < all.Length; i++)
        {
            string lower = all[i].gameObject.name.ToLowerInvariant();
            for (int k = 0; k < keywords.Length; k++)
            {
                if (lower.Contains(keywords[k]))
                    return all[i];
            }
        }
        return null;
    }

    private void ConfigureControls()
    {
        if (maxPlayersSlider != null)
        {
            maxPlayersSlider.wholeNumbers = true;
            if (maxPlayersSlider.maxValue <= maxPlayersSlider.minValue)
            {
                maxPlayersSlider.minValue = 2f;
                maxPlayersSlider.maxValue = 16f;
            }
            maxPlayersSlider.value = Mathf.Clamp(maxPlayersSlider.value, maxPlayersSlider.minValue, maxPlayersSlider.maxValue);
            maxPlayersSlider.onValueChanged.RemoveListener(OnMaxPlayersSliderChanged);
            maxPlayersSlider.onValueChanged.AddListener(OnMaxPlayersSliderChanged);
            UpdateMaxPlayersLabel(Mathf.RoundToInt(maxPlayersSlider.value));
        }

        if (sceneDropdown != null && availableGameplayScenes != null && availableGameplayScenes.Length > 0)
        {
            sceneDropdown.ClearOptions();
            sceneDropdown.AddOptions(new List<string>(availableGameplayScenes));
            sceneDropdown.value = Mathf.Clamp(sceneDropdown.value, 0, availableGameplayScenes.Length - 1);
            sceneDropdown.RefreshShownValue();
        }

        if (createPartyButton != null)
        {
            createPartyButton.onClick.RemoveListener(CreateParty);
            createPartyButton.onClick.AddListener(CreateParty);
        }

        if (startPartyButton != null)
        {
            startPartyButton.onClick.RemoveListener(StartPartyForEveryone);
            startPartyButton.onClick.AddListener(StartPartyForEveryone);
        }

        if (refreshLobbiesButton != null)
        {
            refreshLobbiesButton.onClick.RemoveListener(RefreshLobbyList);
            refreshLobbiesButton.onClick.AddListener(RefreshLobbyList);
        }

        if (addFriendButton != null)
        {
            addFriendButton.onClick.RemoveListener(OnClickAddFriend);
            addFriendButton.onClick.AddListener(OnClickAddFriend);
        }

        if (joinByPartyNumberButton != null)
        {
            joinByPartyNumberButton.onClick.RemoveListener(JoinPartyByNumberInput);
            joinByPartyNumberButton.onClick.AddListener(JoinPartyByNumberInput);
        }

        if (confirmJoinPasswordButton != null)
        {
            confirmJoinPasswordButton.onClick.RemoveListener(ConfirmModalPasswordJoin);
            confirmJoinPasswordButton.onClick.AddListener(ConfirmModalPasswordJoin);
        }

        if (cancelJoinPasswordButton != null)
        {
            cancelJoinPasswordButton.onClick.RemoveListener(ClosePasswordModal);
            cancelJoinPasswordButton.onClick.AddListener(ClosePasswordModal);
        }

        if (joinPasswordModal != null)
            joinPasswordModal.SetActive(false);
    }

    public void OnClickAddFriend()
    {
        string raw = addFriendInput != null ? addFriendInput.text : "";
        AddFriend(raw);
    }

    public bool AddFriend(string friendName)
    {
        string cleaned = string.IsNullOrWhiteSpace(friendName) ? "" : friendName.Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            SetStatus("Enter a friend's name first.");
            return false;
        }

        if (!string.IsNullOrEmpty(PhotonNetwork.NickName) &&
            string.Equals(cleaned, PhotonNetwork.NickName, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("You cannot add yourself.");
            return false;
        }

        for (int i = 0; i < savedFriends.Count; i++)
        {
            if (string.Equals(savedFriends[i], cleaned, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus($"{cleaned} is already in your friends list.");
                return false;
            }
        }

        savedFriends.Add(cleaned);
        SaveFriendsList();

        if (addFriendInput != null)
            addFriendInput.text = "";

        RebuildFriendsListUI();
        SetStatus($"Added {cleaned} to friends.");
        return true;
    }

    public void RemoveFriend(string friendName)
    {
        for (int i = savedFriends.Count - 1; i >= 0; i--)
        {
            if (string.Equals(savedFriends[i], friendName, StringComparison.OrdinalIgnoreCase))
                savedFriends.RemoveAt(i);
        }

        SaveFriendsList();
        RebuildFriendsListUI();
        SetStatus($"Removed {friendName}.");
    }

    public void InviteOrJoinFriend(string friendName)
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
        {
            object partyNumObj = null;
            if (PhotonNetwork.CurrentRoom.CustomProperties != null)
                PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(PropPartyNumber, out partyNumObj);

            string pNum = partyNumObj != null ? partyNumObj.ToString() : PhotonNetwork.CurrentRoom.Name;
            SetStatus($"Invited {friendName} to Party #{pNum}.");
            return;
        }

        for (int i = 0; i < cachedRoomList.Count; i++)
        {
            RoomInfo info = cachedRoomList[i];
            string pName = GetPropString(info, PropPartyName, "");
            if (pName.IndexOf(friendName, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                RequestJoinLobbyRoom(info);
                return;
            }
        }

        if (joinByPartyNumberInput != null && !string.IsNullOrWhiteSpace(joinByPartyNumberInput.text))
        {
            JoinPartyByNumberInput();
            return;
        }

        SetStatus($"Create a party to invite {friendName}, or enter their party #.");
    }

    public void JoinPartyByNumberInput()
    {
        string raw = joinByPartyNumberInput != null ? joinByPartyNumberInput.text.Trim() : "";
        if (string.IsNullOrEmpty(raw))
        {
            SetStatus("Enter a party number first.");
            return;
        }

        if (int.TryParse(raw, out int targetNumber))
        {
            for (int i = 0; i < cachedRoomList.Count; i++)
            {
                RoomInfo info = cachedRoomList[i];
                if (GetPropInt(info, PropPartyNumber, -1) == targetNumber)
                {
                    RequestJoinLobbyRoom(info);
                    return;
                }
            }
        }

        if (!PhotonNetwork.IsConnectedAndReady)
        {
            SetStatus("Not ready to join room.");
            return;
        }

        SetStatus($"Joining '{raw}'...");
        PhotonNetwork.JoinRoom(raw);
    }

    private void LoadFriendsList()
    {
        savedFriends.Clear();
        string json = PlayerPrefs.GetString(PrefFriendsKey, "");
        if (string.IsNullOrWhiteSpace(json)) return;

        LobbyFriendListSave data = JsonUtility.FromJson<LobbyFriendListSave>(json);
        if (data != null && data.friends != null)
        {
            for (int i = 0; i < data.friends.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(data.friends[i]) && !savedFriends.Contains(data.friends[i]))
                    savedFriends.Add(data.friends[i]);
            }
        }
    }

    private void SaveFriendsList()
    {
        LobbyFriendListSave data = new LobbyFriendListSave { friends = new List<string>(savedFriends) };
        PlayerPrefs.SetString(PrefFriendsKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    private void RebuildFriendsListUI()
    {
        for (int i = 0; i < spawnedFriendRows.Count; i++)
        {
            if (spawnedFriendRows[i] != null)
                Destroy(spawnedFriendRows[i]);
        }
        spawnedFriendRows.Clear();

        if (friendsListContent == null || friendRowTemplate == null) return;

        for (int i = 0; i < savedFriends.Count; i++)
        {
            string friend = savedFriends[i];
            GameObject row = Instantiate(friendRowTemplate, friendsListContent);
            row.SetActive(true);
            spawnedFriendRows.Add(row);

            TMP_Text label = row.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
                label.text = friend;

            Button[] buttons = row.GetComponentsInChildren<Button>(true);
            if (buttons.Length > 0)
            {
                buttons[0].onClick.RemoveAllListeners();
                buttons[0].onClick.AddListener(() => InviteOrJoinFriend(friend));
            }
            if (buttons.Length > 1)
            {
                buttons[1].onClick.RemoveAllListeners();
                buttons[1].onClick.AddListener(() => RemoveFriend(friend));
            }
        }
    }

    private void ApplyPartyCreatedState(bool createdActive)
    {
        isInCreatedPartyState = createdActive;

        if (disableOnCreateObjects != null)
        {
            for (int i = 0; i < disableOnCreateObjects.Length; i++)
            {
                if (disableOnCreateObjects[i] != null)
                    disableOnCreateObjects[i].SetActive(!createdActive);
            }
        }

        if (enableOnCreateObjects != null)
        {
            for (int i = 0; i < enableOnCreateObjects.Length; i++)
            {
                if (enableOnCreateObjects[i] != null)
                    enableOnCreateObjects[i].SetActive(createdActive);
            }
        }

        if (createPartyButton != null)
            createPartyButton.interactable = !createdActive;
    }

    private void OnMaxPlayersSliderChanged(float value)
    {
        UpdateMaxPlayersLabel(Mathf.RoundToInt(value));
    }

    private void UpdateMaxPlayersLabel(int maxPlayers)
    {
        if (maxPlayersValueText != null)
            maxPlayersValueText.text = $"Max Players: {maxPlayers}";
    }

    private string GetSelectedTargetScene()
    {
        if (availableGameplayScenes == null || availableGameplayScenes.Length == 0)
            return "GameScene";

        if (sceneDropdown != null)
        {
            int idx = Mathf.Clamp(sceneDropdown.value, 0, availableGameplayScenes.Length - 1);
            return availableGameplayScenes[idx];
        }

        return availableGameplayScenes[0];
    }

    public void RefreshLobbyList()
    {
        if (!PhotonNetwork.IsConnected)
        {
            SetStatus("Not connected to Photon.");
            return;
        }

        if (!PhotonNetwork.InLobby)
            PhotonNetwork.JoinLobby();

        RebuildLobbyListUI();
        RebuildFriendsListUI();
        SetStatus("Lobbies and friends refreshed.");
    }

    public void CreateParty()
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            SetStatus("Wait until connected to Photon before creating a party.");
            return;
        }

        string partyTitle = (partyNameInput != null && !string.IsNullOrWhiteSpace(partyNameInput.text))
            ? partyNameInput.text.Trim()
            : $"{(string.IsNullOrWhiteSpace(PhotonNetwork.NickName) ? "Player" : PhotonNetwork.NickName)}'s Party";

        string partyPassword = passwordInput != null ? passwordInput.text : "";
        int maxPlayers = maxPlayersSlider != null ? Mathf.RoundToInt(maxPlayersSlider.value) : 8;
        bool voiceEnabled = allowVoiceToggle == null || allowVoiceToggle.isOn;
        bool hideFromList = hideFromPublicListToggle != null && hideFromPublicListToggle.isOn;
        string targetScene = GetSelectedTargetScene();

        int partyNumber = UnityEngine.Random.Range(100000, 999999);
        string privateRoomId = $"PRIV_{partyNumber}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
        string lobbyRoomId = $"PARTY_{partyNumber}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";

        Hashtable props = new Hashtable
        {
            { PropPartyName, partyTitle },
            { PropPartyNumber, partyNumber },
            { PropPassword, partyPassword },
            { PropVoiceEnabled, voiceEnabled },
            { PropTargetScene, targetScene },
            { PropPrivateRoomName, privateRoomId },
            { PropStarted, false }
        };

        RoomOptions options = new RoomOptions
        {
            MaxPlayers = (byte)Mathf.Clamp(maxPlayers, 2, 16),
            IsOpen = true,
            IsVisible = !hideFromList,
            CustomRoomProperties = props,
            CustomRoomPropertiesForLobby = new[]
            {
                PropPartyName,
                PropPartyNumber,
                PropPassword,
                PropVoiceEnabled,
                PropTargetScene,
                PropPrivateRoomName,
                PropStarted
            }
        };

        isStartingParty = false;
        ApplyPartyCreatedState(true);
        SetStatus($"Creating party #{partyNumber}...");
        PhotonNetwork.CreateRoom(lobbyRoomId, options, TypedLobby.Default);
    }

    public void StartPartyForEveryone()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
        {
            SetStatus("Only the party host can start the party.");
            return;
        }

        if (isStartingParty) return;
        isStartingParty = true;

        Hashtable currentProps = PhotonNetwork.CurrentRoom.CustomProperties;
        string targetScene = currentProps != null && currentProps.ContainsKey(PropTargetScene)
            ? Convert.ToString(currentProps[PropTargetScene])
            : GetSelectedTargetScene();

        string privateRoomName = currentProps != null && currentProps.ContainsKey(PropPrivateRoomName)
            ? Convert.ToString(currentProps[PropPrivateRoomName])
            : $"PRIV_{UnityEngine.Random.Range(100000, 999999)}";

        int maxPlayers = PhotonNetwork.CurrentRoom.MaxPlayers;
        bool voiceEnabled = currentProps != null && currentProps.ContainsKey(PropVoiceEnabled) && Convert.ToBoolean(currentProps[PropVoiceEnabled]);
        int partyNumber = currentProps != null && currentProps.ContainsKey(PropPartyNumber) ? Convert.ToInt32(currentProps[PropPartyNumber]) : 0;
        string partyTitle = currentProps != null && currentProps.ContainsKey(PropPartyName) ? Convert.ToString(currentProps[PropPartyName]) : "Party";

        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.IsVisible = false;

        Hashtable updateProps = new Hashtable
        {
            { PropStarted, true },
            { PropPrivateRoomName, privateRoomName },
            { PropTargetScene, targetScene }
        };
        PhotonNetwork.CurrentRoom.SetCustomProperties(updateProps);

        photonView.RPC(nameof(RPC_LaunchPrivateParty), RpcTarget.AllBuffered, privateRoomName, targetScene, maxPlayers, voiceEnabled, partyNumber, partyTitle);
    }

    [PunRPC]
    private void RPC_LaunchPrivateParty(string privateRoomName, string targetScene, int maxPlayers, bool voiceEnabled, int partyNumber, string partyTitle)
    {
        SetStatus($"Starting party #{partyNumber} -> Private Room...");

        PlayerPrefs.SetInt("Party_VoiceEnabled", voiceEnabled ? 1 : 0);
        PlayerPrefs.SetInt("Party_Number", partyNumber);
        PlayerPrefs.SetString("Party_Name", partyTitle);
        PlayerPrefs.Save();

        StartCoroutine(TransitionToPrivateRoomAndScene(privateRoomName, targetScene, maxPlayers, voiceEnabled, partyNumber, partyTitle));
    }

    private System.Collections.IEnumerator TransitionToPrivateRoomAndScene(
        string privateRoomName,
        string targetScene,
        int maxPlayers,
        bool voiceEnabled,
        int partyNumber,
        string partyTitle)
    {
        if (PhotonNetwork.InRoom)
        {
            PhotonNetwork.LeaveRoom();
            while (PhotonNetwork.InRoom)
                yield return null;
        }

        while (!PhotonNetwork.IsConnectedAndReady)
            yield return null;

        Hashtable privateProps = new Hashtable
        {
            { PropPartyName, partyTitle },
            { PropPartyNumber, partyNumber },
            { PropVoiceEnabled, voiceEnabled },
            { PropTargetScene, targetScene },
            { PropStarted, true }
        };

        RoomOptions privateOptions = new RoomOptions
        {
            MaxPlayers = (byte)Mathf.Clamp(maxPlayers, 2, 16),
            IsOpen = false,
            IsVisible = false,
            CustomRoomProperties = privateProps
        };

        PhotonNetwork.JoinOrCreateRoom(privateRoomName, privateOptions, TypedLobby.Default);

        while (!PhotonNetwork.InRoom)
            yield return null;

        if (!string.IsNullOrWhiteSpace(targetScene))
        {
            if (PhotonNetwork.IsMasterClient)
                PhotonNetwork.LoadLevel(targetScene);
            else if (!PhotonNetwork.AutomaticallySyncScene)
                UnityEngine.SceneManagement.SceneManager.LoadScene(targetScene);
        }
    }

    private void RequestJoinLobbyRoom(RoomInfo info)
    {
        if (info == null) return;

        bool started = info.CustomProperties != null && info.CustomProperties.ContainsKey(PropStarted) && Convert.ToBoolean(info.CustomProperties[PropStarted]);
        if (started)
        {
            SetStatus("That party has already started.");
            return;
        }

        string requiredPassword = (info.CustomProperties != null && info.CustomProperties.ContainsKey(PropPassword))
            ? Convert.ToString(info.CustomProperties[PropPassword])
            : "";

        if (!string.IsNullOrEmpty(requiredPassword))
        {
            pendingJoinRoomName = info.Name;
            string pName = GetPropString(info, PropPartyName, info.Name);
            int pNum = GetPropInt(info, PropPartyNumber, 0);

            if (joinPasswordModal != null)
            {
                joinPasswordModal.SetActive(true);
                if (joinModalTitleText != null)
                    joinModalTitleText.text = $"Password for {pName} (#{pNum})";
                if (joinModalPasswordInput != null)
                    joinModalPasswordInput.text = "";
                return;
            }
        }

        JoinRoomDirect(info.Name);
    }

    private void ConfirmModalPasswordJoin()
    {
        if (string.IsNullOrEmpty(pendingJoinRoomName)) return;

        RoomInfo targetInfo = cachedRoomList.Find(r => r.Name == pendingJoinRoomName);
        string requiredPassword = (targetInfo != null && targetInfo.CustomProperties != null && targetInfo.CustomProperties.ContainsKey(PropPassword))
            ? Convert.ToString(targetInfo.CustomProperties[PropPassword])
            : "";

        string entered = joinModalPasswordInput != null ? joinModalPasswordInput.text : "";
        if (!string.IsNullOrEmpty(requiredPassword) && entered != requiredPassword)
        {
            SetStatus("Incorrect party password.");
            return;
        }

        string roomToJoin = pendingJoinRoomName;
        ClosePasswordModal();
        JoinRoomDirect(roomToJoin);
    }

    private void ClosePasswordModal()
    {
        pendingJoinRoomName = "";
        if (joinPasswordModal != null)
            joinPasswordModal.SetActive(false);
    }

    private void JoinRoomDirect(string roomName)
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            SetStatus("Not ready to join room.");
            return;
        }

        SetStatus("Joining party...");
        PhotonNetwork.JoinRoom(roomName);
    }

    public override void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        for (int i = 0; i < roomList.Count; i++)
        {
            RoomInfo info = roomList[i];
            int existingIndex = cachedRoomList.FindIndex(r => r.Name == info.Name);

            if (info.RemovedFromList || !info.IsVisible || !info.IsOpen)
            {
                if (existingIndex >= 0)
                    cachedRoomList.RemoveAt(existingIndex);
            }
            else
            {
                if (existingIndex >= 0)
                    cachedRoomList[existingIndex] = info;
                else
                    cachedRoomList.Add(info);
            }
        }

        RebuildLobbyListUI();
    }

    private void RebuildLobbyListUI()
    {
        for (int i = 0; i < spawnedRows.Count; i++)
        {
            if (spawnedRows[i] != null)
                Destroy(spawnedRows[i]);
        }
        spawnedRows.Clear();

        if (lobbyListContent == null || lobbyRowTemplate == null) return;

        for (int i = 0; i < cachedRoomList.Count; i++)
        {
            RoomInfo info = cachedRoomList[i];
            int partyNum = GetPropInt(info, PropPartyNumber, 0);
            if (partyNum == 0) continue;

            GameObject row = Instantiate(lobbyRowTemplate, lobbyListContent);
            row.SetActive(true);
            spawnedRows.Add(row);

            string pName = GetPropString(info, PropPartyName, $"Party #{partyNum}");
            string pass = GetPropString(info, PropPassword, "");
            bool isLocked = !string.IsNullOrEmpty(pass);

            TMP_Text[] texts = row.GetComponentsInChildren<TMP_Text>(true);
            if (texts.Length > 0)
            {
                texts[0].text = $"{pName} | #{partyNum} | {info.PlayerCount}/{info.MaxPlayers} | {(isLocked ? "Locked" : "Open")}";
            }

            Button rowJoinBtn = row.GetComponentInChildren<Button>(true);
            if (rowJoinBtn != null)
            {
                RoomInfo captured = info;
                rowJoinBtn.interactable = info.PlayerCount < info.MaxPlayers;
                rowJoinBtn.onClick.RemoveAllListeners();
                rowJoinBtn.onClick.AddListener(() => RequestJoinLobbyRoom(captured));
            }
        }
    }

    public override void OnJoinedRoom()
    {
        ApplyPartyCreatedState(true);
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        SetStatus("Joined party.");
    }

    public override void OnLeftRoom()
    {
        isStartingParty = false;
        ApplyPartyCreatedState(false);
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        UpdateCurrentPartyDisplay();
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        RefreshStartButtonState();
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        SetStatus($"Could not join party: {message}");
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        ApplyPartyCreatedState(false);
        SetStatus($"Could not create party: {message}");
    }

    private void RefreshStartButtonState()
    {
        if (startPartyButton == null) return;
        bool canStart = PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient && !isStartingParty;
        startPartyButton.interactable = canStart;
    }

    private void UpdateCurrentPartyDisplay()
    {
        if (currentPartyInfoText == null) return;

        if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
        {
            currentPartyInfoText.text = "Party #: None";
            return;
        }

        Hashtable props = PhotonNetwork.CurrentRoom.CustomProperties;
        int pNum = (props != null && props.ContainsKey(PropPartyNumber)) ? Convert.ToInt32(props[PropPartyNumber]) : 0;
        string pName = (props != null && props.ContainsKey(PropPartyName)) ? Convert.ToString(props[PropPartyName]) : PhotonNetwork.CurrentRoom.Name;
        currentPartyInfoText.text = $"{pName}  |  Party #: {pNum}  ({PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers})";
    }

    private void SetStatus(string msg)
    {
        if (statusText != null)
            statusText.text = msg;
    }

    private string GetPropString(RoomInfo info, string key, string fallback)
    {
        if (info != null && info.CustomProperties != null && info.CustomProperties.ContainsKey(key) && info.CustomProperties[key] != null)
            return Convert.ToString(info.CustomProperties[key]);
        return fallback;
    }

    private int GetPropInt(RoomInfo info, string key, int fallback)
    {
        if (info != null && info.CustomProperties != null && info.CustomProperties.ContainsKey(key) && info.CustomProperties[key] != null)
            return Convert.ToInt32(info.CustomProperties[key]);
        return fallback;
    }
}
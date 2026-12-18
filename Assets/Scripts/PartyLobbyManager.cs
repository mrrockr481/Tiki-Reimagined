using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Pun;
using Photon.Realtime;
using Hashtable = ExitGames.Client.Photon.Hashtable;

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

    private T FindByNameContains<T>(Transform root, params string[] keywords) where T : Component
    {
        if (root == null || keywords == null) return null;
        T[] comps = root.GetComponentsInChildren<T>(true);
        for (int i = 0; i < comps.Length; i++)
        {
            string n = comps[i].gameObject.name.ToLowerInvariant();
            for (int k = 0; k < keywords.Length; k++)
            {
                if (!string.IsNullOrEmpty(keywords[k]) && n.Contains(keywords[k]))
                    return comps[i];
            }
        }
        return null;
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
        haRt.anchorMin = new Vector2(0f, 0.3f);
        haRt.anchorMax = new Vector2(1f, 0.7f);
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

        TMP_Text caption = MakeStyledText(go.transform, "Label", availableGameplayScenes != null && availableGameplayScenes.Length > 0 ? availableGameplayScenes[0] : "GameScene", refFontSize);
        caption.alignment = TextAlignmentOptions.Left;
        caption.rectTransform.anchorMin = Vector2.zero;
        caption.rectTransform.anchorMax = Vector2.one;
        caption.rectTransform.offsetMin = new Vector2(8f, 2f);
        caption.rectTransform.offsetMax = new Vector2(-22f, -2f);

        GameObject templateGo = new GameObject("Template", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
        templateGo.transform.SetParent(go.transform, false);
        RectTransform tplRt = templateGo.GetComponent<RectTransform>();
        tplRt.anchorMin = new Vector2(0f, 0f);
        tplRt.anchorMax = new Vector2(1f, 0f);
        tplRt.pivot = new Vector2(0.5f, 1f);
        tplRt.anchoredPosition = new Vector2(0f, -2f);
        tplRt.sizeDelta = new Vector2(0f, 90f);
        templateGo.GetComponent<Image>().color = refBgColor;

        GameObject viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
        viewportGo.transform.SetParent(templateGo.transform, false);
        RectTransform vpRt = viewportGo.GetComponent<RectTransform>();
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.sizeDelta = Vector2.zero;
        viewportGo.GetComponent<Image>().color = Color.white;
        viewportGo.GetComponent<Mask>().showMaskGraphic = false;

        GameObject contentGo = new GameObject("Content", typeof(RectTransform));
        contentGo.transform.SetParent(viewportGo.transform, false);
        RectTransform cRt = contentGo.GetComponent<RectTransform>();
        cRt.anchorMin = new Vector2(0f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(0.5f, 1f);
        cRt.sizeDelta = new Vector2(0f, 24f);

        GameObject itemGo = new GameObject("Item", typeof(RectTransform), typeof(Toggle));
        itemGo.transform.SetParent(contentGo.transform, false);
        RectTransform itRt = itemGo.GetComponent<RectTransform>();
        itRt.anchorMin = new Vector2(0f, 0.5f);
        itRt.anchorMax = new Vector2(1f, 0.5f);
        itRt.sizeDelta = new Vector2(0f, 24f);

        TMP_Text itemText = MakeStyledText(itemGo.transform, "Item Label", "GameScene", refFontSize);
        itemText.alignment = TextAlignmentOptions.Left;
        itemText.rectTransform.anchorMin = Vector2.zero;
        itemText.rectTransform.anchorMax = Vector2.one;
        itemText.rectTransform.offsetMin = new Vector2(10f, 2f);
        itemText.rectTransform.offsetMax = new Vector2(-10f, -2f);

        Toggle itemToggle = itemGo.GetComponent<Toggle>();
        itemToggle.targetGraphic = itemGo.AddComponent<Image>();
        itemToggle.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);

        ScrollRect sr = templateGo.GetComponent<ScrollRect>();
        sr.content = cRt;
        sr.viewport = vpRt;
        sr.horizontal = false;
        sr.vertical = true;

        TMP_Dropdown dd = go.GetComponent<TMP_Dropdown>();
        dd.captionText = caption;
        dd.itemText = itemText;
        dd.template = tplRt;
        templateGo.SetActive(false);

        return dd;
    }

    private Button MakeButton(Transform parent, string objName, string label, float w, float h, Vector2 pos)
    {
        GameObject go = new GameObject(objName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = pos;
        go.GetComponent<Image>().color = refAccentColor;

        TMP_Text txt = MakeStyledText(go.transform, "Text", label, refFontSize);
        txt.rectTransform.anchorMin = Vector2.zero;
        txt.rectTransform.anchorMax = Vector2.one;
        txt.rectTransform.offsetMin = new Vector2(4f, 2f);
        txt.rectTransform.offsetMax = new Vector2(-4f, -2f);

        return go.GetComponent<Button>();
    }

    private void ConfigureControls()
    {
        if (sceneDropdown != null)
        {
            sceneDropdown.ClearOptions();
            List<string> opts = new List<string>();
            if (availableGameplayScenes != null && availableGameplayScenes.Length > 0)
            {
                foreach (string s in availableGameplayScenes)
                {
                    if (!string.IsNullOrWhiteSpace(s))
                        opts.Add(s.Trim());
                }
            }
            if (opts.Count == 0)
                opts.Add("GameScene");

            sceneDropdown.AddOptions(opts);
            sceneDropdown.value = 0;
            sceneDropdown.RefreshShownValue();
        }

        if (maxPlayersSlider != null)
        {
            maxPlayersSlider.onValueChanged.RemoveListener(HandleMaxPlayersChanged);
            maxPlayersSlider.onValueChanged.AddListener(HandleMaxPlayersChanged);
            HandleMaxPlayersChanged(maxPlayersSlider.value);
        }

        if (createPartyButton != null)
        {
            createPartyButton.onClick.RemoveListener(CreateParty);
            createPartyButton.onClick.AddListener(CreateParty);
        }

        if (startPartyButton != null)
        {
            startPartyButton.onClick.RemoveListener(StartParty);
            startPartyButton.onClick.AddListener(StartParty);
        }

        if (refreshLobbiesButton != null)
        {
            refreshLobbiesButton.onClick.RemoveListener(RefreshLobbies);
            refreshLobbiesButton.onClick.AddListener(RefreshLobbies);
        }

        if (addFriendButton != null)
        {
            addFriendButton.onClick.RemoveListener(AddFriendFromInput);
            addFriendButton.onClick.AddListener(AddFriendFromInput);
        }

        if (joinByPartyNumberButton != null)
        {
            joinByPartyNumberButton.onClick.RemoveListener(JoinByPartyNumberFromInput);
            joinByPartyNumberButton.onClick.AddListener(JoinByPartyNumberFromInput);
        }

        if (confirmJoinPasswordButton != null)
        {
            confirmJoinPasswordButton.onClick.RemoveListener(ConfirmPasswordJoin);
            confirmJoinPasswordButton.onClick.AddListener(ConfirmPasswordJoin);
        }

        if (cancelJoinPasswordButton != null)
        {
            cancelJoinPasswordButton.onClick.RemoveListener(ClosePasswordModal);
            cancelJoinPasswordButton.onClick.AddListener(ClosePasswordModal);
        }

        if (joinPasswordModal != null)
            joinPasswordModal.SetActive(false);
    }

    private void HandleMaxPlayersChanged(float value)
    {
        if (maxPlayersValueText != null)
            maxPlayersValueText.text = $"Max Players: {Mathf.RoundToInt(value)}";
    }

    public void RefreshLobbies()
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            SetStatus("Connecting / waiting for Photon...");
            return;
        }

        if (!PhotonNetwork.InLobby && !PhotonNetwork.InRoom)
            PhotonNetwork.JoinLobby();

        RebuildLobbyListUI();
        SetStatus("Lobbies refreshed.");
    }

    public void CreateParty()
    {
        if (!PhotonNetwork.IsConnectedAndReady)
        {
            SetStatus("Not connected to Photon Master Server yet.");
            return;
        }

        SavedPlayerAccount account = PlayerAccountStorage.LoadOrCreateAccount();
        PhotonNetwork.NickName = account.displayName;
        PhotonNetwork.AutomaticallySyncScene = true;

        string rawName = partyNameInput != null && !string.IsNullOrWhiteSpace(partyNameInput.text)
            ? partyNameInput.text.Trim()
            : $"{account.displayName}'s Party";

        string pass = passwordInput != null ? passwordInput.text.Trim() : "";
        byte maxPl = maxPlayersSlider != null ? (byte)Mathf.Clamp(Mathf.RoundToInt(maxPlayersSlider.value), 2, 16) : (byte)8;
        bool voiceOn = allowVoiceToggle == null || allowVoiceToggle.isOn;
        bool isPrivate = hideFromPublicListToggle != null && hideFromPublicListToggle.isOn;
        string targetScene = GetSelectedGameplayScene();
        string partyNumber = UnityEngine.Random.Range(100000, 999999).ToString();

        string roomId = $"Party_{partyNumber}_{Guid.NewGuid().ToString("N").Substring(0, 6)}";

        Hashtable customProps = new Hashtable
        {
            { PropPartyName, rawName },
            { PropPartyNumber, partyNumber },
            { PropPassword, pass },
            { PropVoiceEnabled, voiceOn },
            { PropTargetScene, targetScene },
            { PropPrivateRoomName, roomId },
            { PropStarted, false }
        };

        RoomOptions options = new RoomOptions
        {
            MaxPlayers = maxPl,
            IsOpen = true,
            IsVisible = !isPrivate,
            CustomRoomProperties = customProps,
            CustomRoomPropertiesForLobby = new[]
            {
                PropPartyName,
                PropPartyNumber,
                PropPassword,
                PropVoiceEnabled,
                PropTargetScene,
                PropStarted
            }
        };

        isStartingParty = false;
        isInCreatedPartyState = true;
        SetStatus($"Creating party '{rawName}' (#{partyNumber})...");
        PhotonNetwork.CreateRoom(roomId, options, TypedLobby.Default);
    }

    public void StartParty()
    {
        if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
        {
            SetStatus("Join or create a party room first.");
            return;
        }

        if (!PhotonNetwork.IsMasterClient)
        {
            SetStatus("Only the party leader can start the match.");
            return;
        }

        string sceneToLoad = GetSelectedGameplayScene();
        if (PhotonNetwork.CurrentRoom.CustomProperties != null &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(PropTargetScene, out object sceneObj) &&
            sceneObj is string roomScene && !string.IsNullOrWhiteSpace(roomScene))
        {
            sceneToLoad = roomScene.Trim();
        }

        isStartingParty = true;
        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.IsVisible = false;

        Hashtable props = new Hashtable
        {
            { PropStarted, true },
            { PropTargetScene, sceneToLoad }
        };
        PhotonNetwork.CurrentRoom.SetCustomProperties(props);

        RefreshStartButtonState();
        SetStatus($"Starting '{sceneToLoad}' for all party members...");
        PhotonNetwork.LoadLevel(sceneToLoad);
    }

    private string GetSelectedGameplayScene()
    {
        if (sceneDropdown != null && sceneDropdown.options != null && sceneDropdown.options.Count > 0)
        {
            int idx = Mathf.Clamp(sceneDropdown.value, 0, sceneDropdown.options.Count - 1);
            string chosen = sceneDropdown.options[idx].text;
            if (!string.IsNullOrWhiteSpace(chosen))
                return chosen.Trim();
        }

        if (availableGameplayScenes != null && availableGameplayScenes.Length > 0 && !string.IsNullOrWhiteSpace(availableGameplayScenes[0]))
            return availableGameplayScenes[0].Trim();

        return "GameScene";
    }

    public void JoinByPartyNumberFromInput()
    {
        if (joinByPartyNumberInput == null) return;
        JoinPartyByNumber(joinByPartyNumberInput.text.Trim());
    }

    public void JoinPartyByNumber(string partyNumber)
    {
        if (string.IsNullOrWhiteSpace(partyNumber)) return;
        string cleanNum = partyNumber.Trim().TrimStart('#');

        for (int i = 0; i < cachedRoomList.Count; i++)
        {
            RoomInfo info = cachedRoomList[i];
            if (info.CustomProperties != null &&
                info.CustomProperties.TryGetValue(PropPartyNumber, out object numObj) &&
                numObj != null &&
                numObj.ToString().Equals(cleanNum, StringComparison.OrdinalIgnoreCase))
            {
                TryJoinRoomInfo(info);
                return;
            }
        }

        SetStatus($"No active party found with #{cleanNum}.");
    }

    private void TryJoinRoomInfo(RoomInfo info)
    {
        if (info == null) return;

        if (!PhotonNetwork.IsConnectedAndReady)
        {
            SetStatus("Not connected yet.");
            return;
        }

        if (info.PlayerCount >= info.MaxPlayers)
        {
            SetStatus("Party is full.");
            return;
        }

        string requiredPass = "";
        if (info.CustomProperties != null && info.CustomProperties.TryGetValue(PropPassword, out object passObj) && passObj != null)
            requiredPass = passObj.ToString();

        if (!string.IsNullOrEmpty(requiredPass))
        {
            pendingJoinRoomName = info.Name;
            if (joinPasswordModal != null)
            {
                if (joinModalTitleText != null)
                    joinModalTitleText.text = $"Enter Password ({GetRoomPartyName(info)})";
                if (joinModalPasswordInput != null)
                    joinModalPasswordInput.text = "";
                joinPasswordModal.SetActive(true);
            }
            return;
        }

        PhotonNetwork.AutomaticallySyncScene = true;
        SetStatus($"Joining {GetRoomPartyName(info)}...");
        PhotonNetwork.JoinRoom(info.Name);
    }

    private void ConfirmPasswordJoin()
    {
        string entered = joinModalPasswordInput != null ? joinModalPasswordInput.text.Trim() : "";
        string targetRoom = pendingJoinRoomName;
        ClosePasswordModal();

        if (string.IsNullOrEmpty(targetRoom)) return;

        for (int i = 0; i < cachedRoomList.Count; i++)
        {
            RoomInfo info = cachedRoomList[i];
            if (info.Name == targetRoom)
            {
                string requiredPass = "";
                if (info.CustomProperties != null && info.CustomProperties.TryGetValue(PropPassword, out object passObj) && passObj != null)
                    requiredPass = passObj.ToString();

                if (!string.Equals(entered, requiredPass, StringComparison.Ordinal))
                {
                    SetStatus("Incorrect party password.");
                    return;
                }
                break;
            }
        }

        PhotonNetwork.AutomaticallySyncScene = true;
        SetStatus("Joining protected party...");
        PhotonNetwork.JoinRoom(targetRoom);
    }

    private void ClosePasswordModal()
    {
        pendingJoinRoomName = "";
        if (joinPasswordModal != null)
            joinPasswordModal.SetActive(false);
    }

    public void AddFriendFromInput()
    {
        if (addFriendInput == null) return;
        string name = addFriendInput.text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;

        if (!savedFriends.Contains(name))
        {
            savedFriends.Add(name);
            SaveFriendsList();
            RebuildFriendsListUI();
        }

        addFriendInput.text = "";
        SetStatus($"Added friend: {name}");
    }

    public void RemoveFriend(string friendName)
    {
        if (string.IsNullOrWhiteSpace(friendName)) return;
        if (savedFriends.Remove(friendName))
        {
            SaveFriendsList();
            RebuildFriendsListUI();
        }
    }

    private void LoadFriendsList()
    {
        savedFriends.Clear();
        string json = PlayerPrefs.GetString(PrefFriendsKey, "");
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                LobbyFriendListSave data = JsonUtility.FromJson<LobbyFriendListSave>(json);
                if (data != null && data.friends != null)
                {
                    for (int i = 0; i < data.friends.Count; i++)
                    {
                        string f = data.friends[i]?.Trim();
                        if (!string.IsNullOrEmpty(f) && !savedFriends.Contains(f))
                            savedFriends.Add(f);
                    }
                }
            }
            catch
            {
                // Ignore malformed saved list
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

        if (friendsListContent == null || friendRowTemplate == null)
            return;

        for (int i = 0; i < savedFriends.Count; i++)
        {
            string friendName = savedFriends[i];
            GameObject row = Instantiate(friendRowTemplate, friendsListContent);
            row.SetActive(true);
            spawnedFriendRows.Add(row);

            TMP_Text lbl = row.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
                lbl.text = friendName;

            Button[] btns = row.GetComponentsInChildren<Button>(true);
            if (btns.Length > 0 && btns[0] != null)
            {
                string captured = friendName;
                btns[0].onClick.RemoveAllListeners();
                btns[0].onClick.AddListener(() => SetStatus($"Party #{GetCurrentPartyNumber()}: invite {captured}"));
            }
            if (btns.Length > 1 && btns[1] != null)
            {
                string captured = friendName;
                btns[1].onClick.RemoveAllListeners();
                btns[1].onClick.AddListener(() => RemoveFriend(captured));
            }
        }
    }

    private void RebuildLobbyListUI()
    {
        for (int i = 0; i < spawnedRows.Count; i++)
        {
            if (spawnedRows[i] != null)
                Destroy(spawnedRows[i]);
        }
        spawnedRows.Clear();

        if (lobbyListContent == null || lobbyRowTemplate == null)
            return;

        for (int i = 0; i < cachedRoomList.Count; i++)
        {
            RoomInfo info = cachedRoomList[i];
            if (info == null || info.RemovedFromList || !info.IsVisible)
                continue;

            GameObject row = Instantiate(lobbyRowTemplate, lobbyListContent);
            row.SetActive(true);
            spawnedRows.Add(row);

            string pName = GetRoomPartyName(info);
            string pNum = GetRoomPartyNumber(info);
            string pScene = GetRoomTargetScene(info);
            bool locked = HasRoomPassword(info);

            TMP_Text txt = row.GetComponentInChildren<TMP_Text>(true);
            if (txt != null)
                txt.text = $"{pName} | #{pNum} | {pScene} | {info.PlayerCount}/{info.MaxPlayers}{(locked ? " [Lock]" : "")}";

            Button joinBtn = row.GetComponentInChildren<Button>(true);
            if (joinBtn != null)
            {
                RoomInfo captured = info;
                joinBtn.interactable = info.IsOpen && info.PlayerCount < info.MaxPlayers;
                joinBtn.onClick.RemoveAllListeners();
                joinBtn.onClick.AddListener(() => TryJoinRoomInfo(captured));
            }
        }
    }

    public override void OnRoomListUpdate(List<RoomInfo> roomList)
    {
        if (roomList == null) return;

        for (int i = 0; i < roomList.Count; i++)
        {
            RoomInfo updated = roomList[i];
            int existingIndex = cachedRoomList.FindIndex(r => r.Name == updated.Name);

            if (updated.RemovedFromList || !updated.IsVisible || !updated.IsOpen)
            {
                if (existingIndex >= 0)
                    cachedRoomList.RemoveAt(existingIndex);
            }
            else
            {
                if (existingIndex >= 0)
                    cachedRoomList[existingIndex] = updated;
                else
                    cachedRoomList.Add(updated);
            }
        }

        RebuildLobbyListUI();
    }

    public override void OnJoinedLobby()
    {
        SetStatus($"In lobby as {PhotonNetwork.NickName}");
        RebuildLobbyListUI();
    }

    public override void OnCreatedRoom()
    {
        isInCreatedPartyState = true;
        SetStatus($"Party created! (#{GetCurrentPartyNumber()})");
    }

    public override void OnJoinedRoom()
    {
        isInCreatedPartyState = true;
        ApplyPartyCreatedState(true);
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        SetStatus($"Joined party #{GetCurrentPartyNumber()} ({PhotonNetwork.CurrentRoom?.PlayerCount}/{PhotonNetwork.CurrentRoom?.MaxPlayers})");
    }

    public override void OnLeftRoom()
    {
        isStartingParty = false;
        isInCreatedPartyState = false;
        ApplyPartyCreatedState(false);
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        SetStatus("Left party room.");
    }

    public override void OnPlayerEnteredRoom(Player newPlayer)
    {
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        SetStatus($"{newPlayer.NickName} joined the party.");
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        SetStatus($"{otherPlayer.NickName} left the party.");
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        RefreshStartButtonState();
        UpdateCurrentPartyDisplay();
        SetStatus($"Party leader is now {newMasterClient.NickName}.");
    }

    public override void OnCreateRoomFailed(short returnCode, string message)
    {
        isInCreatedPartyState = false;
        ApplyPartyCreatedState(false);
        SetStatus($"Create failed: {message}");
    }

    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        SetStatus($"Join failed: {message}");
    }

    private void ApplyPartyCreatedState(bool inParty)
    {
        if (disableOnCreateObjects != null)
        {
            for (int i = 0; i < disableOnCreateObjects.Length; i++)
            {
                if (disableOnCreateObjects[i] != null)
                    disableOnCreateObjects[i].SetActive(!inParty);
            }
        }

        if (enableOnCreateObjects != null)
        {
            for (int i = 0; i < enableOnCreateObjects.Length; i++)
            {
                if (enableOnCreateObjects[i] != null)
                    enableOnCreateObjects[i].SetActive(inParty);
            }
        }
    }

    private void RefreshStartButtonState()
    {
        if (startPartyButton == null) return;
        startPartyButton.interactable = PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient && !isStartingParty;
    }

    private void UpdateCurrentPartyDisplay()
    {
        if (currentPartyInfoText == null) return;

        if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
        {
            currentPartyInfoText.text = "Party #: None";
            return;
        }

        string pName = GetCurrentPartyName();
        string pNum = GetCurrentPartyNumber();
        currentPartyInfoText.text = $"{pName} | #{pNum} ({PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers})";
    }

    private string GetCurrentPartyName()
    {
        if (PhotonNetwork.CurrentRoom?.CustomProperties != null &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(PropPartyName, out object val) && val != null)
            return val.ToString();
        return PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.Name : "Party";
    }

    private string GetCurrentPartyNumber()
    {
        if (PhotonNetwork.CurrentRoom?.CustomProperties != null &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(PropPartyNumber, out object val) && val != null)
            return val.ToString();
        return "000000";
    }

    private string GetRoomPartyName(RoomInfo info)
    {
        if (info?.CustomProperties != null && info.CustomProperties.TryGetValue(PropPartyName, out object val) && val != null)
            return val.ToString();
        return info != null ? info.Name : "Party";
    }

    private string GetRoomPartyNumber(RoomInfo info)
    {
        if (info?.CustomProperties != null && info.CustomProperties.TryGetValue(PropPartyNumber, out object val) && val != null)
            return val.ToString();
        return "000000";
    }

    private string GetRoomTargetScene(RoomInfo info)
    {
        if (info?.CustomProperties != null && info.CustomProperties.TryGetValue(PropTargetScene, out object val) && val != null && !string.IsNullOrWhiteSpace(val.ToString()))
            return val.ToString();
        return GetSelectedGameplayScene();
    }

    private bool HasRoomPassword(RoomInfo info)
    {
        if (info?.CustomProperties != null && info.CustomProperties.TryGetValue(PropPassword, out object val) && val != null)
            return !string.IsNullOrEmpty(val.ToString());
        return false;
    }

    private void SetStatus(string msg)
    {
        if (statusText != null)
            statusText.text = msg;
        Debug.Log($"[PartyLobbyManager] {msg}");
    }
}
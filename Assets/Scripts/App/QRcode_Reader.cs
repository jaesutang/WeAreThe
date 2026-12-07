using UnityEngine;
using UnityEngine.UI;
using ZXing;

public class QRcode_Reader : MonoBehaviour
{
    [Header("UI (Inspector에서 연결)")]
    [SerializeField] private Button scanButton;      // 스캔 시작/중지 버튼
    [SerializeField] private RawImage cameraView;    // 웹캠 미리보기 (선택)
    [SerializeField] private Text buttonLabel;       // 버튼 텍스트 (선택)

    private WebCamTexture camTexture;
    private IBarcodeReader barcodeReader;
    private bool isScanning = false;

    private float scanInterval = 0.5f; // 0.5초마다 디코드 시도
    private float timer = 0f;
    private string lastResult = "";

    void Start()
    {
        barcodeReader = new BarcodeReader
        {
            AutoRotate = true,
            Options = new ZXing.Common.DecodingOptions { TryHarder = true }
        };

        scanButton.onClick.AddListener(ToggleScan);
        UpdateLabel();
    }

    void ToggleScan()
    {
        if (isScanning) StopScan();
        else StartScan();
    }

    void StartScan()
    {
        if (WebCamTexture.devices.Length == 0)
        {
            Debug.LogError("웹캠을 찾을 수 없습니다.");
            return;
        }

        camTexture = new WebCamTexture(WebCamTexture.devices[0].name, 1280, 720);
        camTexture.Play();

        if (cameraView != null)
        {
            cameraView.texture = camTexture;
            cameraView.enabled = true;
        }

        isScanning = true;
        lastResult = "";
        UpdateLabel();
        Debug.Log("QR 스캔 시작 — 웹캠에 QR을 비춰주세요.");
    }

    void StopScan()
    {
        if (camTexture != null)
        {
            camTexture.Stop();
            camTexture = null;
        }
        if (cameraView != null)
        {
            cameraView.texture = null;
            cameraView.enabled = false;
        }

        isScanning = false;
        UpdateLabel();
        Debug.Log("QR 스캔 중지.");
    }

    void Update()
    {
        if (!isScanning || camTexture == null || camTexture.width < 100) return;
        // S 키: 현재 웹캠 프레임을 PNG로 저장
        if (isScanning && camTexture != null && Input.GetKeyDown(KeyCode.S))
        {
            var tex = new Texture2D(camTexture.width, camTexture.height);
            tex.SetPixels32(camTexture.GetPixels32());
            tex.Apply();
            string path = Application.dataPath + "/frame.png";
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Debug.Log($"프레임 저장: {path} ({camTexture.width}x{camTexture.height})");
            Destroy(tex);
        }

        timer += Time.deltaTime;
        if (timer < scanInterval) return;
        timer = 0f;

        try
        {
            var result = barcodeReader.Decode(
                camTexture.GetPixels32(), camTexture.width, camTexture.height);

            if (result != null && result.Text != lastResult)
            {
                lastResult = result.Text;
                Debug.Log($"[QR 인식 성공] {result.Text}");
                ParseUserData(result.Text);
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"디코드 오류: {e.Message}");
        }

       
        

    }

    void ParseUserData(string text)
    {
        // uid만 담긴 QR (현재 방식) → Firestore에서 사용자 데이터 조회
        if (!text.TrimStart().StartsWith("{"))
        {
            Debug.Log($"[uid 인식] {text} → Firestore 조회 시작");
            var loader = GetComponent<FirestoreUserLoader>();
            if (loader != null) loader.LoadUser(text);
            else Debug.LogError("FirestoreUserLoader 컴포넌트가 같은 GameObject에 없습니다.");
            return;
        }

        // JSON이 통째로 담긴 QR (예전 방식 호환)
        try
        {
            var data = JsonUtility.FromJson<UserData>(text);
            Debug.Log($"[캐릭터 데이터] uid={data.uid}, name={data.name}, " +
                      $"top={data.equipped?.top}, hair={data.equipped?.hair}, color={data.equipped?.color}");
            // TODO: 여기서 캐릭터 스폰 (Method A: 프리팹 Instantiate)
        }
        catch
        {
            Debug.Log("JSON 형식이 아닌 QR입니다. 원문만 출력했습니다.");
        }
    }

    void UpdateLabel()
    {
        if (buttonLabel != null)
            buttonLabel.text = isScanning ? "스캔 중지" : "QR 스캔 시작";
    }

    void OnDestroy()
    {
        if (camTexture != null) camTexture.Stop();
    }
}

[System.Serializable]
public class UserData
{
    public string uid;
    public string name;
    public Equipped equipped;
}

[System.Serializable]
public class Equipped
{
    public string top;
    public string hair;
    public string color;
}

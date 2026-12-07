using UnityEngine;
using TMPro;
using System.IO.Ports;
using System.Threading;
using System;

public class EncoderTest : MonoBehaviour
{
    [Header("1. UI 연결")]
    public TextMeshProUGUI speedText;
    public TextMeshProUGUI paceText;
    public TextMeshProUGUI distanceText;

    [Header("2. 속도 조절 (보정값)")]
    public float metersPerPulse = 0.002f;

    [Header("3. 반응성 설정(엔코더 -> 속도)")]
    public float accelerationSpeed = 5f;
    public float decelerationSpeed = 10f;

    [Header("4. 하드웨어 설정")]
    public string portName = "COM3";
    public int baudRate = 115200;

    [Header("5. 테스트(런닝머신 없을 때) - 키보드 시뮬")]
    public bool useKeyboardSimulation = true;
    public KeyCode forwardKey = KeyCode.W;
    public KeyCode forwardKey2 = KeyCode.UpArrow;

    [Tooltip("키를 꾹 누르면 엔코더가 얼마나 빠르게 증가할지(가속)")]
    public float simPulseAccelPerSec = 8000f;
    [Tooltip("최대 엔코더 증가 속도(pulses/sec)")]
    public float simMaxPulseRate = 30000f;
    [Tooltip("키를 떼면 감소하는 비율(감속)")]
    public float simPulseDecelPerSec = 12000f;

    [Header("6. 속도 제한")]
    public float maxSpeedKmh = 40f;

    [ContextMenu("시뮬레이션 값 초기화 (2.0km/h 제한 해결)")]
    public void ResetSimulationValues()
    {
        metersPerPulse = 0.002f;
        simMaxPulseRate = 30000f;
        Debug.Log("시뮬레이션 값이 초기화되었습니다. 이제 더 빠른 속도 테스트가 가능합니다.");
    }

    [Header("7. 캐릭터(본체) 연동")]
    public CharacterController characterController;
    public Vector3 moveDirection = Vector3.forward;

    [Header("8. 애니메이션 연동")]
    public Animator characterAnimator;
    public string animatorSpeedParam = "SpeedKmh";
    public float animatorDamping = 0.15f;

    [Header("9. 안정화(버벅임/Idle 유지)")]
    [Tooltip("이 값 이하(km/h)는 0으로 고정해서 Idle/NeckStretching 유지")]
    public float stopDeadzoneKmh = 0.5f;

    [Tooltip("UI/애니/이동에 쓰는 속도 스무딩 시간(초). 작을수록 즉각 반응, 클수록 부드러움")]
    public float speedSmoothTime = 0.15f;

    [Header("10. 중력")]
    public bool applyGravity = true;
    public float gravityMultiplier = 1f;

    // --- 내부(통신) ---
    private SerialPort _serialPort;
    private Thread _readThread;
    private bool _isReading = false;

    // 엔코더 공유값
    private long _sharedEncoderPos = 0;

    // 엔코더 기반 계산용
    private long _currentEncoderPos = 0;
    private long _lastEncoderPos = 0;
    private bool _isInitialized = false;

    // 목표 속도(계산 결과) / 스무딩 속도
    private float _targetSpeedMs = 0f;       // FixedUpdate에서 계산되는 "원시 목표"
    private float _smoothedSpeedMs = 0f;     // Update에서 사용할 "부드러운 속도"
    private float _smoothVelRef = 0f;        // SmoothDamp reference

    private double _totalDistance = 0f;

    // 시뮬용
    private float _simPulseRate = 0f;   // pulses/sec
    private float _simPulseAccum = 0f;  // fractional pulses

    void Start()
    {
        Debug.Log("EncoderTest 시작");

        // 자동 연결(실수 방지)
        if (characterController == null)
            characterController = GetComponent<CharacterController>();

        if (characterAnimator == null)
            characterAnimator = GetComponent<Animator>();

        if (!useKeyboardSimulation)
            OpenConnection();
    }

    void OnDestroy()
    {
        CloseConnection();
    }

    void Update()
    {
        // 1) 입력/시뮬
        if (useKeyboardSimulation)
            SimulateEncoderByKeyboard();

        // 2) 목표속도 -> 스무딩속도
        _smoothedSpeedMs = Mathf.SmoothDamp(
            _smoothedSpeedMs,
            _targetSpeedMs,
            ref _smoothVelRef,
            speedSmoothTime
        );

        // 3) 이동/애니/UI
        MoveCharacterCC();
        UpdateAnimation();
        UpdateUI();
    }

    void FixedUpdate()
    {
        // 엔코더 -> 속도 계산 (물리 타임스텝)
        long rawPos = Interlocked.Read(ref _sharedEncoderPos);

        if (!_isInitialized)
        {
            _currentEncoderPos = rawPos;
            _lastEncoderPos = rawPos;
            _isInitialized = true;
            return;
        }

        _currentEncoderPos = rawPos;
        long delta = _currentEncoderPos - _lastEncoderPos;
        _lastEncoderPos = _currentEncoderPos;

        // 노이즈 필터(너무 큰 튐)
        if (Mathf.Abs(delta) > 2000) return;

        // 1) 거리 및 계산 속도
        float moveDistance = Mathf.Abs(delta) * metersPerPulse; // meters
        _totalDistance += moveDistance;

        float calculatedSpeedMs = moveDistance / Time.fixedDeltaTime; // m/s

        // 2) 가속/감속 스무딩
        if (calculatedSpeedMs > _targetSpeedMs)
            _targetSpeedMs = Mathf.Lerp(_targetSpeedMs, calculatedSpeedMs, Time.fixedDeltaTime * accelerationSpeed);
        else
            _targetSpeedMs = Mathf.Lerp(_targetSpeedMs, calculatedSpeedMs, Time.fixedDeltaTime * decelerationSpeed);

        // 3) 제한 (필요시 다시 활성화 가능)
        // float maxSpeedMs = maxSpeedKmh / 3.6f;
        // _targetSpeedMs = Mathf.Clamp(_targetSpeedMs, 0f, maxSpeedMs);

        // 너무 작으면 0으로
        if (_targetSpeedMs < 0.05f) _targetSpeedMs = 0f;
    }

    // -------------------------
    // CharacterController 이동
    // -------------------------
    void MoveCharacterCC()
    {
        if (characterController == null) return;

        Vector3 dir = moveDirection.normalized;
        float moveSpeedMs = _smoothedSpeedMs;

        // 데드존: 멈춤 안정화
        float kmh = moveSpeedMs * 3.6f;
        if (kmh < stopDeadzoneKmh) moveSpeedMs = 0f;

        Vector3 move = dir * moveSpeedMs * Time.deltaTime;

        if (applyGravity)
        {
            // 접지 안정화: grounded면 살짝 아래로 누르기
            float yVel = characterController.isGrounded ? -1f : Physics.gravity.y * gravityMultiplier;
            move.y += yVel * Time.deltaTime;
        }

        characterController.Move(move);
    }

    // -------------------------
    // 애니메이션
    // -------------------------
    void UpdateAnimation()
    {
        if (characterAnimator == null || string.IsNullOrEmpty(animatorSpeedParam)) return;

        float kmh = _smoothedSpeedMs * 3.6f;
        if (kmh < stopDeadzoneKmh) kmh = 0f;

        characterAnimator.SetFloat(animatorSpeedParam, kmh, animatorDamping, Time.deltaTime);
    }

    // -------------------------
    // UI
    // -------------------------
    void UpdateUI()
    {
        float kmh = _smoothedSpeedMs * 3.6f;
        if (kmh < stopDeadzoneKmh) kmh = 0f;

        if (speedText != null)
            speedText.text = $"{kmh:F1} km/h";

        if (distanceText != null)
            distanceText.text = $"{_totalDistance:F0} m";

        if (paceText != null)
        {
            if (kmh > 1.0f)
            {
                float paceRaw = 60f / kmh; // min/km
                if (paceRaw < 60f)
                {
                    int paceMin = (int)paceRaw;
                    int paceSec = (int)((paceRaw - paceMin) * 60);
                    paceText.text = $"{paceMin}'{paceSec:D2}'' /km";
                }
                else paceText.text = "Walk Faster";
            }
            else
            {
                paceText.text = "-'--'' /km";
            }
        }
    }

    // -------------------------
    // 키보드 시뮬(엔코더 증가)
    // -------------------------
    void SimulateEncoderByKeyboard()
    {
        bool isForwardHeld = Input.GetKey(forwardKey) || Input.GetKey(forwardKey2);
        float dt = Time.deltaTime;

        if (isForwardHeld)
        {
            _simPulseRate += simPulseAccelPerSec * dt;
            // 리밋 제거
        }
        else
        {
            _simPulseRate -= simPulseDecelPerSec * dt;
            _simPulseRate = Mathf.Max(0f, _simPulseRate);
        }

        _simPulseAccum += _simPulseRate * dt;

        if (_simPulseAccum >= 1f)
        {
            long add = (long)_simPulseAccum;
            _simPulseAccum -= add;
            Interlocked.Add(ref _sharedEncoderPos, add);
        }
    }

    // -------------------------
    // 시리얼 통신
    // -------------------------
    void OpenConnection()
    {
        try
        {
            _serialPort = new SerialPort(portName, baudRate);
            _serialPort.ReadTimeout = 10;
            _serialPort.Open();
            _isReading = true;
            _readThread = new Thread(ReadSerialLoop);
            _readThread.Start();
            Debug.Log($"<color=green>아두이노({portName}) 연결 성공!</color>");
        }
        catch (UnauthorizedAccessException)
        {
            Debug.LogError($"<color=red>연결 실패: 액세스가 거부되었습니다.</color>\n" +
                           $"<b>아두이노 IDE 시리얼 모니터를 꺼주세요.</b>");
            PrintAvailablePorts();
        }
        catch (Exception e)
        {
            Debug.LogError($"연결 실패 ({portName}): {e.Message}");
            PrintAvailablePorts();
        }
    }

    void PrintAvailablePorts()
    {
        string[] ports = SerialPort.GetPortNames();
        Debug.Log($"사용 가능한 포트 ({ports.Length}개): " + string.Join(", ", ports));
    }

    void CloseConnection()
    {
        _isReading = false;
        if (_readThread != null && _readThread.IsAlive) _readThread.Join(100);
        if (_serialPort != null && _serialPort.IsOpen) _serialPort.Close();
    }

    void ReadSerialLoop()
    {
        while (_isReading && _serialPort != null && _serialPort.IsOpen)
        {
            try
            {
                string line = _serialPort.ReadLine();
                if (line.StartsWith("H,"))
                {
                    long val = long.Parse(line.Split(',')[1]);
                    Interlocked.Exchange(ref _sharedEncoderPos, val);
                }
            }
            catch { }
        }
    }
}

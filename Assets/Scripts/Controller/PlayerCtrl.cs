using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerCtrl : BaseCtrl
{

    #region 基礎参数
    private Controls _controls;

    [SerializeField]
    private int _airJumpCountMax = 1;
    private float _airJumpCount;
    [SerializeField]
    private float _dashSpeed = 16f;
    private float _dashDuration = 0.2f;
    [SerializeField]
    private int _dashCountMax = 1; // 衝刺最大次數 (在 Inspector 設定)
    private int _dashCount;        // 當前剩餘衝刺次數

    [Header("玩家動作音效")]
    [SerializeField] private AudioClip _jumpSound;    // 跳躍聲
    [SerializeField] private AudioClip _dashSound;    // 衝刺聲
    [SerializeField] private AudioClip _respawnSound; // 復活聲

    #endregion 基礎参数

    #region 公用参数
    /// <summary>
    /// 產生一組預設好的控制檔
    /// </summary>
    public Controls InputCtrl => _controls ??= new Controls();
    /// <summary>
    /// 從輸入取得的方向向量
    /// </summary>
    public override Vector2 MoveInput => InputCtrl.Play.Move.ReadValue<Vector2>();

    /// <summary>
    /// 角度補償(攝影機側轉量)
    /// </summary>
    public override Quaternion AngComp
    {
        get
        {
            return Quaternion.Euler(0f, GameManager.mainCameraRota.y, 0f);
        }
    }

    /// <summary>
    /// 是否可以執行空中跳躍
    /// </summary>
    public bool CanAirJump => _airJumpCount > 0;

    /// <summary>
    /// 是否開啟無限衝刺 (SettingsManager 尚未載入時視為關閉)
    /// </summary>
    private bool InfiniteDash => SettingsManager.Instance != null && SettingsManager.Instance.InfiniteDash;
    #endregion 公用参数

    #region 復活參數
    [Header("復活設定")]

    [SerializeField]
    private GameObject _respawnVFX;     // 復活特效預製體
    [SerializeField]
    private float _respawnDelay = 2f;   // 死亡後躺在地上的等待時間

    // 【新增】自動記錄的出生點座標與旋轉，不需要在 Inspector 拖曳！
    private Vector3 _initialSpawnPos;
    private Quaternion _initialSpawnRot;
    #endregion 復活參數

    #region 生命周期
    // 【新增標記】記錄玩家是否已經被初始化過，避免切換場景被 base.Awake() 補滿血
    private static bool _isInitialized = false;

    protected override void Awake()
    {
        // 如果是跨場景搬移過來的舊玩家，不需要再次執行 initialization 補血
        if (_isInitialized && GameManager.playerCtrl == this)
        {
            _initialSpawnPos = transform.position;
            _initialSpawnRot = transform.rotation;
            return;
        }

        // 1. 只有「第一次」生成玩家時才會執行 base.Awake() 滿血初始化
        base.Awake();
        _isInitialized = true;

        // 2. 記錄剛生成時的出生點座標與面向角度
        _initialSpawnPos = transform.position;
        _initialSpawnRot = transform.rotation;
    }

    private void OnEnable()
    {
        GameManager.SetCurrentPlayer(this);
        // 用 lambda 在每次血量變化時才讀取最新的血條委派，GamingUI 晚載入也能正常更新
        SetOnHPChangedEvent((hp, maxHP) => GameManager.UpdatePlayerHPBar?.Invoke(hp, maxHP));
        InputCtrl.Play.Enable();
        //操作行爲事件訂閲
        InputCtrl.Play.Jump.performed += Jump;
        InputCtrl.Play.Attack.performed += Attack;
        InputCtrl.Play.Dash.performed += Dash;

        // 【關鍵修復】每次載入新場景後，用目前身上的實際血量手動刷新一次 UI 畫面
        // 沒有載入 GamingUI 時血條委派為 null，用 ?.Invoke 避免報錯
        GameManager.UpdatePlayerHPBar?.Invoke(CurrentHP, MaxHP);
    }

    private void OnDisable()
    {
        InputCtrl.Play.Disable();
        //操作行爲事件取消訂閲
        InputCtrl.Play.Jump.performed -= Jump;
        InputCtrl.Play.Attack.performed -= Attack;
        InputCtrl.Play.Dash.performed -= Dash;
    }

    private void OnDestroy()
    {
        if (GameManager.playerCtrl == this)
        {
            GameManager.SetCurrentPlayer(null);
            _isInitialized = false; // 當玩家物件真的被 Destroy 掉（例如返回主選單）時重置標記
        }
    }


    void Start()
    {

    }


    /// <summary>
    /// 動畫更新
    /// </summary>
    void AnimaUpdate()
    {
        animaCtrl.SetBool(AniHash.IsMoving, IsMoving);
        animaCtrl.SetBool(AniHash.IsGrounded, IsGrounded);
        animaCtrl.SetBool(AniHash.IsAttacking, IsAttacking);
        animaCtrl.SetFloat(AniHash.MoveMulti, MoveMulti);
        animaCtrl.SetFloat(AniHash.VelocityY, VelocityY);
        animaCtrl.SetInteger(AniHash.Combo, Combo);

        // 【手動修改】將字串 "DashBlend" 改為 Hash 變數 AniHash.DashBlend
        animaCtrl.SetFloat(AniHash.DashBlend, IsGrounded ? 0f : 1f);
    }
    #endregion 生命周期

    #region 角色物理控制 
    /// <summary>
    /// 重力，增强角色跳躍
    /// </summary>
    protected override void Gravity()
    {
        base.Gravity();
        if (IsGrounded)
        {
            _airJumpCount = _airJumpCountMax;
            _dashCount = _dashCountMax; // 【新增】觸地時重置衝刺次數
        }
    }

    #endregion 角色物理控制

    #region 跳躍功能
    /// <summary>
    /// 跳躍事件
    /// </summary>
    /// <param name="context">接收輸入</param>
    void Jump(InputAction.CallbackContext context)
    {
        // 【新增修正】如果已經死亡，直接無視跳躍請求
        if (IsDead) return;
        if (state == State.Attack || state == State.Dash) return;

        if (IsGrounded || CanAirJump)
        {
            // --- 【新增邏輯】只要有跳躍動作，就恢復衝刺次數 ---
            _dashCount = _dashCountMax;
            // 【新增】播放跳躍音效
            // 原代碼：if (_audioSource && _jumpSound) _audioSource.PlayOneShot(_jumpSound);
            // 修改為：
            if (_jumpSound != null)
            {
                AudioSource.PlayClipAtPoint(_jumpSound, transform.position);
            }
            if (IsGrounded) JumpHandle();
            else
            {
                _airJumpCount--;
                _jumpPower = 0.5f;
                JumpHandle();
            }
        }
    }


    #endregion 跳躍功能

    #region 攻擊功能
    private void Attack(InputAction.CallbackContext context)
    {
        // 【新增修正】如果已經死亡，直接無視衝刺請求
        if (IsDead) return;
        if (state == State.Dash) return;

        if (IsAttacking && _inComboWindow)
        {
            Combo++;
            AttackHandle();
            _inComboWindow = false;
        }
        else if (!IsAttacking)
        {//完全停止攻擊后：連續重啓
            Combo = 1;
            AttackHandle();
        }
    }
    #endregion 攻擊功能

    #region 衝刺功能

    private void Dash(InputAction.CallbackContext context)
    {
        // 輸出當前所有狀態，這樣您在 Console 就能直接看懂為何無法衝刺
        Debug.Log($"[Dash Debug] 狀態: {state} | 無限衝刺: {InfiniteDash} | 剩餘次數: {_dashCount}");

        if (IsDead) return;

        // 檢查狀態是否卡在攻擊中
        if (state == State.Attack)
        {
            Debug.Log("衝刺失敗：正在攻擊中");
            return;
        }

        if (state == State.Dash)
        {
            Debug.Log("衝刺失敗：已經在衝刺了");
            return;
        }

        // 核心判斷：如果不開無限衝刺 且 次數用完，才禁止
        if (!InfiniteDash && _dashCount <= 0)
        {
            Debug.Log("衝刺失敗：沒次數了，且未開啟無限衝刺");
            return;
        }

        // 執行衝刺前扣除次數 (如果是無限模式則不扣)
        if (!InfiniteDash)
        {
            _dashCount--;
            Debug.Log($"衝刺成功，剩餘次數: {_dashCount}");
        }
        else
        {
            Debug.Log("衝刺成功 (無限模式)");
        }

        // 【手動修改】將字串 "DashBlend" 改為 Hash 變數 AniHash.DashBlend
        animaCtrl.SetFloat(AniHash.DashBlend, IsGrounded ? 0f : 1f);

        ChangeState(State.Dash);
        animaCtrl.SetTrigger(AniHash.DashTrigger);
        _ = DashHandle();
    }

    private async Task DashHandle()
    {
        // 1. 播放衝刺音效
        // 原代碼：if (_audioSource && _dashSound) _audioSource.PlayOneShot(_dashSound);
        // 修改為：
        if (_dashSound != null)
        {
            AudioSource.PlayClipAtPoint(_dashSound, transform.position);
        }

        // 2. 獲取 CharacterController (這是 Unity 內建組件)
        var controller = GetComponent<CharacterController>();
        if (controller == null) return;

        // 3. 設定初始速度
        transform.rotation = Quaternion.LookRotation(transform.forward);
        _velocity = transform.forward * _dashSpeed;
        _velocity.y = 0;

        // 4. 等待時間 (增加 try-catch 以捕捉潛在崩潰)
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(_dashDuration));
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("衝刺延遲中斷: " + e.Message);
            return;
        }

        // 5. 【關鍵修改】：檢查狀態是否還是 Dash，如果是才歸零並切換
        // 如果期間變成了 Dead 或其他狀態，則不執行這段歸零動作
        if (state == State.Dash)
        {
            _velocity = Vector3.zero;
            ChangeState(IsGrounded ? State.Idle : State.Jump);
        }
    }
    #endregion 衝刺功能

    #region 玩家死亡與復活
    protected override void Die()
    {
        base.Die(); // 先執行 BaseCtrl 的死亡邏輯 (切換Dead狀態、播死亡動畫、扣血)
                    // 在這裡直接加上累計
        //GameManager.AddDeathCount();
        Debug.Log("[數據統計] 玩家觸發覆寫死亡，累計次數 +1");
        _ = RespawnHandle(); // 啟動非同步的復活程序
    }

    private async Task RespawnHandle()
    {
        // 1. 等待死亡動畫播完
        await Task.Delay(TimeSpan.FromSeconds(_respawnDelay));

        // 2. 恢復滿血、切換狀態
        _HP = MaxHP;
        ChangeState(State.Idle);

        // 【關鍵修復】呼叫 AnimaCtrl 的重置方法，強制將動畫重置回 Idle 姿態
        if (animaCtrl != null)
        {
            animaCtrl.ResetAnima();
        }

        // 3. 關閉控制器 -> 瞬移回出生的原點 -> 重新開啟控制器
        charCtrl.enabled = false;
        transform.position = _initialSpawnPos;
        transform.rotation = _initialSpawnRot;
        charCtrl.enabled = true;

        // 4. 播放復活音效
        if (_respawnSound != null)
        {
            AudioSource.PlayClipAtPoint(_respawnSound, transform.position);
        }

        // 5. 播放復活特效
        if (_respawnVFX != null)
        {
            Instantiate(_respawnVFX, transform.position, transform.rotation);
        }

        // 6. 更新 UI 血條
        GameManager.UpdatePlayerHPBar?.Invoke(CurrentHP, MaxHP);
    }
    public override void TakeDamage(float damage)
    {
        // 直接訪問 SettingsManager 檢查狀態
        if (SettingsManager.Instance != null && SettingsManager.Instance.GodMode)
        {
            Debug.Log("無敵模式開啟，無視傷害");
            return;
        }
        base.TakeDamage(damage);
    }

    #endregion
}

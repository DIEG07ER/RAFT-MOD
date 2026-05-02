using UnityEngine;
using HarmonyLib;
using System;
using System.Reflection;

public class DomesticacionMod : Mod
{
    private Harmony harmony;

    public void Start()
    {
        harmony = new Harmony("com.diego.domesticacionmod");
        harmony.PatchAll();
        Debug.Log("[DomesticacionMod] Cargado.");
    }

    public void OnModUnload()
    {
        harmony?.UnpatchAll("com.diego.domesticacionmod");
    }
}

public class SalvajeCapturado : MonoBehaviour
{
    private Transform lockedPivot;
    private Network_Player carryingPlayer;
    private bool estaEnBalsa = false;
    private bool siendoCargado = false;
    private Vector3 posicionLocalBalsa;
    private DisplayTextManager textManager;
    private float cooldownTimer = 0f;

    private AnimatorController animController;
    private Transform modelTransform;
    private float anguloActual = 0f;
    private float timerDireccion = 0f;
    private float delayDireccion = 3f;
    private const float VELOCIDAD = 1.2f;
    private const float RADIO_SEPARACION = 1.8f;

    private bool esAve = false;
    private bool esJabali = false;
    private bool esHiena = false;
    private bool esPolarBear = false;
    private bool esMamaBear = false;
    private float offsetSuelo = 0.02f;
    private float alturaVuelo = 1.2f;
    private float offsetModeloY = 0f; // compensacion rotacion modelo

    private int layerBlock;

    void Start()
    {
        var gm = SingletonGeneric<GameManager>.Singleton;
        if (gm != null) lockedPivot = gm.lockedPivot;

        esAve = GetComponent<AI_NetworkBehaviour_StoneBird>() != null;
        esJabali = GetComponent<AI_NetworkBehaviour_Boar>() != null ||
                   GetComponent<AI_NetworkBehaviour_Pig>() != null;
        esHiena = GetComponent<AI_NetworkBehaviour_Hyena>() != null ||
                  GetComponent<AI_NetworkBehaviour_HyenaBoss>() != null;
        esPolarBear = GetComponent<AI_NetworkBehaviour_PolarBear>() != null;
        esMamaBear = GetComponent<AI_NetworkBehaviour_MamaBear>() != null;

        if (esAve) offsetSuelo = alturaVuelo;
        else offsetSuelo = 0.02f;

        layerBlock = 1 << LayerMask.NameToLayer("Block");

        var stateMachine = GetComponentInChildren<AI_StateMachine_Animal>();
        if (stateMachine != null)
        {
            animController = stateMachine.animController;
            if (animController != null)
                modelTransform = animController.transform;
        }

        // Detectar offset de rotacion del modelo respecto al root
        // Si el modelo apunta diferente al root, calculamos el offset
        if (modelTransform != null)
        {
            float dotForward = Vector3.Dot(modelTransform.forward, transform.forward);
            float dotRight = Vector3.Dot(modelTransform.forward, transform.right);
            if (dotForward < -0.5f)
                offsetModeloY = 180f;
            else if (dotRight > 0.5f)
                offsetModeloY = -90f;
            else if (dotRight < -0.5f)
                offsetModeloY = 90f;
            else
                offsetModeloY = 0f;
        }

        foreach (var rb in GetComponentsInChildren<Rigidbody>())
        { rb.isKinematic = true; rb.useGravity = false; }
        foreach (var agent in GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>())
            agent.enabled = false;
        foreach (var cc in GetComponentsInChildren<CharacterController>())
            cc.enabled = false;
        foreach (var wf in GetComponentsInChildren<WaterFloatSemih_Rigidbody>())
            wf.enabled = false;

        if (esAve && animController != null)
        {
            animController.SetBool("Flying", false);
            animController.SetFloat("FlySpeed", 0f);
            animController.SetFloat("Speed", 0f);
        }
        if (esJabali && animController != null)
        {
            animController.SetBool("Charging", false);
            animController.SetFloat("Speed", 0f);
            var boarSM = GetComponentInChildren<AI_StateMachine_Boar>();
            if (boarSM != null) boarSM.SetIsCurrentlyFearless(false);
        }
        if (animController != null)
        {
            animController.SetBool("Attack", false);
            animController.SetFloat("Speed", 0f);
        }

        anguloActual = UnityEngine.Random.Range(0f, 360f);
        transform.eulerAngles = new Vector3(0, anguloActual, 0);

        var canvas = ComponentManager<CanvasHelper>.Value;
        if (canvas != null) textManager = canvas.displayTextManager;

        delayDireccion = UnityEngine.Random.Range(2f, 4f);

        StartCoroutine(IniciarEnSuelo());
    }

    private System.Collections.IEnumerator IniciarEnSuelo()
    {
        yield return new WaitForSeconds(0.15f);
        SnapAlSuelo();
        AnclarseABalsa();
    }

    private void SnapAlSuelo()
    {
        if (Physics.Raycast(transform.position + Vector3.up * 2f, Vector3.down,
            out RaycastHit hit, 10f, LayerMasks.MASK_GroundMask, QueryTriggerInteraction.Ignore))
        {
            transform.position = hit.point + Vector3.up * offsetSuelo;
            transform.eulerAngles = new Vector3(0, anguloActual, 0);
        }
    }

    void Update()
    {
        cooldownTimer -= Time.deltaTime;

        if (siendoCargado)
        {
            ManejarSiendoCargado();
            return;
        }

        if (estaEnBalsa && lockedPivot != null)
            MoverEnBalsa();

        if (cooldownTimer <= 0f)
            MostrarTextoCargar();
    }

    private void MoverEnBalsa()
    {
        timerDireccion += Time.deltaTime;
        if (timerDireccion >= delayDireccion)
        {
            timerDireccion = 0f;
            delayDireccion = UnityEngine.Random.Range(2f, 5f);
            anguloActual = Mathf.Round(UnityEngine.Random.Range(0f, 7f)) * 45f;
        }

        // Aplicar rotacion con compensacion de modelo
        Quaternion rotObjetivo = Quaternion.Euler(0, anguloActual + offsetModeloY, 0);
        transform.rotation = Quaternion.Slerp(transform.rotation, rotObjetivo, 6f * Time.deltaTime);
        transform.eulerAngles = new Vector3(0, transform.eulerAngles.y, 0);

        // Direccion SIEMPRE forward del modelo — no del root
        Vector3 direccionFrente;
        if (modelTransform != null)
        {
            direccionFrente = modelTransform.forward;
            direccionFrente.y = 0;
            direccionFrente.Normalize();
        }
        else
        {
            direccionFrente = transform.forward;
            direccionFrente.y = 0;
            direccionFrente.Normalize();
        }

        // SEPARACION sin trabarse
        bool hayAnimalCerca = false;
        Collider[] cercanos = Physics.OverlapSphere(transform.position, RADIO_SEPARACION);
        foreach (var col in cercanos)
        {
            if (col.gameObject == gameObject) continue;
            if (col.gameObject.layer == LayerMask.NameToLayer("Ragdoll")) continue;
            var otro = col.GetComponentInParent<SalvajeCapturado>();
            if (otro == null) continue;
            Vector3 diff = transform.position - otro.transform.position;
            if (diff.magnitude < RADIO_SEPARACION && diff.magnitude > 0.01f)
            {
                diff.y = 0;
                // Girar hacia direccion opuesta — angulo limpio multiplo de 45
                float anguloAlejarse = Quaternion.LookRotation(diff.normalized).eulerAngles.y;
                anguloActual = Mathf.Round(anguloAlejarse / 45f) * 45f;
                timerDireccion = 0f;
                delayDireccion = UnityEngine.Random.Range(1.5f, 3f);
                hayAnimalCerca = true;
                break;
            }
        }

        // OBSTACULO — detectar valla con raycast + pushback para evitar vibración
        RaycastHit hitObstaculo;
        bool hayObstaculo = Physics.Raycast(
            transform.position + Vector3.up * 0.4f,
            direccionFrente, out hitObstaculo, 0.9f, layerBlock);

        if (hayObstaculo && !hayAnimalCerca)
        {
            // Pushback: alejar del obstaculo para evitar vibración
            Vector3 pushback = -direccionFrente * 0.15f;
            transform.position += pushback;

            // Girar usando normal del impacto para alejarse limpiamente
            Vector3 reflexion = Vector3.Reflect(direccionFrente, hitObstaculo.normal);
            reflexion.y = 0;
            float anguloReflexion = Quaternion.LookRotation(reflexion.normalized).eulerAngles.y;
            anguloActual = Mathf.Round(anguloReflexion / 45f) * 45f;
            timerDireccion = 0f;
            delayDireccion = UnityEngine.Random.Range(1f, 2.5f);
            return;
        }

        if (!hayAnimalCerca && !hayObstaculo)
        {
            if (esAve)
            {
                transform.position += direccionFrente * VELOCIDAD * Time.deltaTime;
                if (Physics.Raycast(transform.position + Vector3.up * 2f, Vector3.down,
                    out RaycastHit hitSuelo, 10f, LayerMasks.MASK_GroundMask,
                    QueryTriggerInteraction.Ignore))
                {
                    float alturaTarget = hitSuelo.point.y + alturaVuelo;
                    transform.position = new Vector3(
                        transform.position.x,
                        Mathf.Lerp(transform.position.y, alturaTarget, 5f * Time.deltaTime),
                        transform.position.z);
                }
            }
            else
            {
                Vector3 posicionFutura = transform.position + direccionFrente * VELOCIDAD * Time.deltaTime;
                bool haySuelo = Physics.Raycast(
                    posicionFutura + Vector3.up * 0.3f, Vector3.down,
                    out RaycastHit hitSuelo, 1.5f, LayerMasks.MASK_GroundMask);

                if (haySuelo && Helper.ObjectIsOnLayerParentedToRaft(
                    hitSuelo.transform.gameObject, LayerMasks.MASK_GroundMask_Raft))
                {
                    transform.position += direccionFrente * VELOCIDAD * Time.deltaTime;
                    transform.position = new Vector3(
                        transform.position.x,
                        hitSuelo.point.y + offsetSuelo,
                        transform.position.z);
                }
                else
                {
                    anguloActual = (anguloActual + 180f) % 360f;
                    timerDireccion = 0f;
                }
            }
        }

        posicionLocalBalsa = lockedPivot.InverseTransformPoint(transform.position);

        if (animController != null)
        {
            animController.SetFloat("Speed", VELOCIDAD);
            if (esAve) { animController.SetBool("Flying", false); animController.SetFloat("FlySpeed", 0f); }
            if (esJabali) { animController.SetBool("Charging", false); animController.SetBool("IsCharging", false); }
            animController.SetBool("Attack", false);
        }
    }

    private void ManejarSiendoCargado()
    {
        if (carryingPlayer == null) return;

        Vector3 targetPos = carryingPlayer.transform.position
            + carryingPlayer.transform.forward * 0.6f
            + Vector3.up * 0.8f;

        transform.position = Vector3.Lerp(transform.position, targetPos, 15f * Time.deltaTime);
        transform.rotation = Quaternion.Slerp(transform.rotation,
            Quaternion.Euler(0, carryingPlayer.transform.eulerAngles.y, 0), 10f * Time.deltaTime);

        if (animController != null)
        {
            animController.SetFloat("Speed", 0f);
            if (esAve) animController.SetBool("Flying", false);
            if (esJabali) animController.SetBool("Charging", false);
        }

        if (carryingPlayer.IsLocalPlayer && MyInput.GetButtonDown("Interact") && cooldownTimer <= 0f)
            SoltarAnimal();
    }

    private void MostrarTextoCargar()
    {
        if (textManager == null || siendoCargado) return;
        var localPlayer = ComponentManager<Network_Player>.Value;
        if (localPlayer == null) return;
        if (!Helper.LocalPlayerIsWithinDistance(transform.position, Player.UseDistance)) return;
        if (PlayerItemManager.IsBusy) return;
        if (CanvasHelper.ActiveMenu != MenuType.None) return;

        textManager.ShowText(Helper.GetTerm("Game/CarryAnimal"),
            MyInput.Keybinds["Interact"].MainKey, 0, 1, clearAllTexts: false);

        if (MyInput.GetButtonDown("Interact"))
            CargarAnimal(localPlayer);
    }

    public void CargarAnimal(Network_Player player)
    {
        if (player == null || PlayerItemManager.IsBusy) return;

        siendoCargado = true;
        carryingPlayer = player;
        estaEnBalsa = false;
        transform.SetParent(null);

        PlayerItemManager.IsBusy = true;
        player.PlayerItemManager.HideItemInHand();

        textManager?.HideDisplayTexts();
        cooldownTimer = 0.4f;
        if (animController != null) animController.SetFloat("Speed", 0f);
    }

    public void SoltarAnimal()
    {
        if (carryingPlayer == null) return;

        siendoCargado = false;
        PlayerItemManager.IsBusy = false;

        transform.position = carryingPlayer.transform.position
            + carryingPlayer.transform.forward * 1.5f;
        transform.eulerAngles = new Vector3(0, anguloActual, 0);

        carryingPlayer = null;
        cooldownTimer = 0.4f;
        timerDireccion = 0f;
        anguloActual = UnityEngine.Random.Range(0f, 360f);

        if (animController != null) animController.SetFloat("Speed", 0f);

        SnapAlSuelo();
        AnclarseABalsa();
    }

    private void AnclarseABalsa()
    {
        if (lockedPivot == null) return;

        if (Physics.Raycast(transform.position + Vector3.up * 1f, Vector3.down,
            out RaycastHit hit, 6f, LayerMasks.MASK_GroundMask, QueryTriggerInteraction.Ignore))
        {
            if (Helper.ObjectIsOnLayerParentedToRaft(hit.transform.gameObject, LayerMasks.MASK_GroundMask_Raft))
            {
                estaEnBalsa = true;
                transform.SetParent(lockedPivot);
                transform.position = hit.point + Vector3.up * offsetSuelo;
                transform.eulerAngles = new Vector3(0, anguloActual, 0);
                posicionLocalBalsa = lockedPivot.InverseTransformPoint(transform.position);
                return;
            }
        }
        estaEnBalsa = false;
        transform.SetParent(null);
    }
}

// =====================================================================
// ANIMALES DOMESTICABLES
// =====================================================================
[HarmonyPatch(typeof(AI_NetworkBehaviour_Domestic), "Start")]
public class Patch_Domestic_Start
{
    static readonly MethodInfo m_QuickTame = typeof(AI_NetworkBehaviour_Domestic)
        .GetMethod("QuickTame", BindingFlags.NonPublic | BindingFlags.Instance);

    static void Postfix(AI_NetworkBehaviour_Domestic __instance)
    {
        if (__instance.IsTamed) return;
        bool esDomesticable = __instance is AI_NetworkBehaviour_Llama ||
                              __instance is AI_NetworkBehaviour_Goat ||
                              __instance is AI_NetworkBehaviour_Chicken;
        if (!esDomesticable) return;
        m_QuickTame?.Invoke(__instance, null);
    }
}

// =====================================================================
// ANIMALES SALVAJES
// =====================================================================
[HarmonyPatch(typeof(AI_NetworkBehaviour_Animal), "Awake")]
public class Patch_Animal_Awake
{
    static readonly FieldInfo f_startState = typeof(AI_StateMachine)
        .GetField("startState", BindingFlags.NonPublic | BindingFlags.Instance);

    static void Postfix(AI_NetworkBehaviour_Animal __instance)
    {
        bool esSalvajeDomesticable =
            __instance is AI_NetworkBehaviour_Bear ||
            __instance is AI_NetworkBehaviour_MamaBear ||
            __instance is AI_NetworkBehaviour_Boar ||
            __instance is AI_NetworkBehaviour_Pig ||
            __instance is AI_NetworkBehaviour_StoneBird ||
            __instance is AI_NetworkBehaviour_Hyena ||
            __instance is AI_NetworkBehaviour_HyenaBoss ||
            __instance is AI_NetworkBehaviour_PolarBear;

        if (!esSalvajeDomesticable) return;

        var captureScript = __instance.GetComponentInChildren<CaptureAnimal>();
        if (captureScript == null)
            captureScript = __instance.gameObject.AddComponent<CaptureAnimal>();
        captureScript.IsCapturable = true;

        captureScript.OnIsCaptured += () =>
        {
            var stateMachine = __instance.GetComponentInChildren<AI_StateMachine_Animal>();

            if (stateMachine != null && Raft_Network.IsHost)
            {
                var startState = f_startState?.GetValue(stateMachine) as AI_State;
                if (startState != null)
                    stateMachine.ChangeState(startState);
            }

            // Fix ave: caer al suelo inmediatamente
            if (__instance is AI_NetworkBehaviour_StoneBird)
            {
                var sm = __instance.GetComponentInChildren<AI_StateMachine_StoneBird>();
                if (sm != null)
                {
                    sm.animController.SetBool("Flying", false);
                    sm.animController.SetFloat("FlySpeed", 0f);
                }
                // Buscar suelo debajo y colocar ahi
                if (Physics.Raycast(__instance.transform.position + Vector3.up * 0.5f,
                    Vector3.down, out RaycastHit hit, 100f,
                    LayerMasks.MASK_GroundMask, QueryTriggerInteraction.Ignore))
                {
                    __instance.transform.position = hit.point + Vector3.up * 0.1f;
                }
                else
                {
                    // Si no hay suelo debajo buscar arriba tambien
                    if (Physics.Raycast(__instance.transform.position, Vector3.down,
                        out RaycastHit hit2, 200f))
                    {
                        __instance.transform.position = hit2.point + Vector3.up * 0.1f;
                    }
                }
                __instance.transform.eulerAngles = new Vector3(0, __instance.transform.eulerAngles.y, 0);
            }

            foreach (var sm in __instance.GetComponentsInChildren<MonoBehaviour>(true))
            {
                string n = sm.GetType().Name;
                if (n.StartsWith("AI_State") || n.StartsWith("AI_StateMachine"))
                    sm.enabled = false;
            }

            foreach (var dmg in __instance.GetComponentsInChildren<DamageBox_Networked>(true))
                dmg.enabled = false;

            if (__instance is AI_NetworkBehaviour_Pig pig)
            {
                var netBox = typeof(AI_NetworkBehaviour_Pig)
                    .GetField("netBox", BindingFlags.Public | BindingFlags.Instance)
                    ?.GetValue(pig) as MonoBehaviour;
                if (netBox != null) netBox.enabled = false;
            }

            if (__instance.gameObject.GetComponent<SalvajeCapturado>() == null)
                __instance.gameObject.AddComponent<SalvajeCapturado>();
        };
    }
}

[HarmonyPatch(typeof(AI_Component_SeePlayerSwitchState), "UpdateState")]
public class Patch_SeePlayer
{
    static bool Prefix(AI_Component_SeePlayerSwitchState __instance)
    {
        var animal = __instance.GetComponentInParent<AI_NetworkBehaviour_Animal>();
        if (animal == null) return true;
        if (animal.GetComponent<SalvajeCapturado>() != null) return false;
        var capture = animal.GetComponentInChildren<CaptureAnimal>();
        if (capture != null && capture.IsCaptured) return false;
        return true;
    }
}

[HarmonyPatch(typeof(AI_State_MeleeAttack), "UpdateState")]
public class Patch_MeleeAttack
{
    static bool Prefix(AI_State_MeleeAttack __instance)
    {
        var animal = __instance.GetComponentInParent<AI_NetworkBehaviour_Animal>();
        if (animal == null) return true;
        if (animal.GetComponent<SalvajeCapturado>() != null) return false;
        var capture = animal.GetComponentInChildren<CaptureAnimal>();
        if (capture != null && capture.IsCaptured) return false;
        return true;
    }
}
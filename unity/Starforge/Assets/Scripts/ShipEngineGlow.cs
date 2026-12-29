using UnityEngine;

/// <summary>Pulses emissive engine material for a painted sci-fi thruster look.</summary>
[RequireComponent(typeof(Renderer))]
public class ShipEngineGlow : MonoBehaviour
{
    public Color baseEmission = new(0.15f, 0.75f, 1f);
    public float pulseSpeed = 3.2f;
    public float pulseAmount = 0.45f;

    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    Renderer _renderer;
    Material _material;
    Color _peak;

    void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _material = _renderer.material;
        _peak = baseEmission * (1.6f + pulseAmount);
        _material.EnableKeyword("_EMISSION");
    }

    void Update()
    {
        if (_material == null)
            return;

        var t = (Mathf.Sin(Time.time * pulseSpeed) + 1f) * 0.5f;
        var emission = Color.Lerp(baseEmission, _peak, t);
        _material.SetColor(EmissionColorId, emission);
    }

    void OnDestroy()
    {
        if (_material != null)
            Destroy(_material);
    }
}
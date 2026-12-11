using System.Text.Json.Nodes;

namespace WorkoutAgentic.Api.Features.Nlu;

// responseSchema que fuerza la salida del LLM al spec NLU §1/§2 (ADR-0002 S2).
// El prompt exige "no inventar": todas las claves se devuelven, con null para
// los datos ausentes. Required evita ramificaciones por claves opcionales.
// Los límites numéricos y de cantidad se validan en el
// backend: maxItems/minimum multiplican los estados del generador (ADR-0056).
// Los nombres de enum intencionalmente iguales al spec
// (CARGA_EJERCICIO…) y de unidad como el spec §2.
internal static class NluSchema
{
    public const string Json = """
    {
      "type": "object",
      "properties": {
        "intent": {
          "type": "string",
          "enum": ["CARGA_EJERCICIO", "CARGA_SERIE", "CIERRE", "AYUDA", "INVALIDO"]
        },
        "confianza": { "type": "number" },
        "ejercicio": { "type": "string", "nullable": true },
        "ejercicio_normalizado": { "type": "string", "nullable": true },
        "serie": { "type": "integer", "nullable": true },
        "cantidad_series": { "type": "integer", "nullable": true },
        "repeticiones": { "type": "integer", "nullable": true },
        "peso": { "type": "number", "nullable": true },
        "unidad": {
          "type": "string",
          "enum": ["kg", "lb", "peso_corporal", "tiempo"],
          "nullable": true
        },
        "tiempo_segundos": { "type": "integer", "nullable": true },
        "descanso_segundos": { "type": "integer", "nullable": true },
        "comentarios": { "type": "string", "nullable": true },
        "observaciones": { "type": "string", "nullable": true },
        "ultima_serie": { "type": "boolean", "nullable": true },
        "siguiente_ejercicio_texto": { "type": "string", "nullable": true },
        "series_enumeradas": { "type": "boolean", "nullable": true },
        "ejercicios_combinados": {
          "type": "array", "nullable": true,
          "items": {
            "type": "object",
            "properties": {
              "ejercicio": { "type": "string" },
              "carga_externa": { "type": "boolean", "nullable": true }
            },
            "required": ["ejercicio", "carga_externa"]
          }
        },
        "es_rm": { "type": "boolean", "nullable": true },
        "series": {
          "type": "array",
          "nullable": true,
          "items": {
            "type": "object",
            "properties": {
              "serie": { "type": "integer" },
              "repeticiones": { "type": "integer", "nullable": true },
              "peso": { "type": "number", "nullable": true },
              "unidad": { "type": "string", "enum": ["kg", "lb", "peso_corporal"], "nullable": true },
              "comentarios": { "type": "string", "nullable": true },
              "observaciones": { "type": "string", "nullable": true },
              "es_rm": { "type": "boolean", "nullable": true }
            },
            "required": ["serie", "repeticiones", "peso", "unidad", "comentarios", "observaciones", "es_rm"]
          }
        },
        "aclarar": {
          "type": "object",
          "nullable": true,
          "properties": {
            "campo": {
              "type": "string",
              "enum": ["ejercicio", "serie", "reps", "peso", "tiempo", "unidad", "valor_exacto", "rm"]
            },
            "pregunta": { "type": "string", "nullable": true }
          },
          "required": ["campo", "pregunta"]
        }
      },
      "required": ["intent", "confianza", "ejercicio", "ejercicio_normalizado", "serie", "cantidad_series", "repeticiones", "peso", "unidad", "tiempo_segundos", "descanso_segundos", "comentarios", "observaciones", "ultima_serie", "siguiente_ejercicio_texto", "series_enumeradas", "ejercicios_combinados", "es_rm", "series", "aclarar"]
    }
    """;

    public static JsonNode ComoJson() => JsonNode.Parse(Json)!;
}

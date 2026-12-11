using WorkoutAgentic.Api.Data;

namespace WorkoutAgentic.Api.Features.Nlu;

// ─── Intent spec NLU §1 (nombres del spec; representación del dominio) ───
public enum IntentoCaptura
{
    CargaEjercicio,
    CargaSerie,
    Cierre,
    AyudaConsulta,
    Invalido,
}

// Etapa 2: clasificación de intención. Exito=false → el worker deriva a
// aclaración/error de etapa (nunca a un intent inventado).
public sealed record ClasificacionIntent(
    bool Exito,
    IntentoCaptura Intento,
    double? Confianza,
    string? ErrorTitulo)
{
    public static ClasificacionIntent Ok(IntentoCaptura intento, double? confianza) =>
        new(Exito: true, Intento: intento, Confianza: confianza, ErrorTitulo: null);

    public static ClasificacionIntent Fallo(string titulo) =>
        new(Exito: false, Intento: IntentoCaptura.Invalido, Confianza: null, ErrorTitulo: titulo);
}

// Etapa 3: entidades normalizadas del spec §2. TODO nullable por diseño:
// regla madre "no inventar" — el null significa "el alumno no lo dijo".
public sealed record EntidadesNlu(
    string? EjercicioTexto,
    int? SerieOrdinal,
    int? CantidadSeries,
    int? Reps,
    decimal? PesoKg,
    Unidad? Unidad,
    int? TiempoSegundos,
    int? DescansoSegundos,
    string? CampoAclarar,
    string? PreguntaAclarar,
    string? EjercicioNormalizado = null,
    string? Comments = null,
    string? Observations = null,
    IReadOnlyList<SeriesDetail>? Series = null,
    bool? IsOneRepMax = null,
    bool? TargetsLastSeries = null,
    IReadOnlyList<CombinationExercise>? CombinedExercises = null,
    bool? SeriesFromOrdinals = null);

// Miembros literales en orden de mención; solo metadatos de interpretación.
public sealed record CombinationExercise(string Exercise, bool? ExternalLoad);

// Ordinal relativo 1..N en un alta por cantidad; ordinal real al actualizar.
public sealed record SeriesDetail(
    int Ordinal,
    int? Reps = null,
    decimal? Weight = null,
    Unidad? Unit = null,
    string? Comments = null,
    string? Observations = null,
    bool? IsOneRepMax = null);

public sealed record EntidadesExtraidas(
    bool Exito,
    EntidadesNlu? Entidades,
    string? ErrorTitulo,
    string? FollowingExerciseText = null)
{
    public static EntidadesExtraidas Ok(EntidadesNlu entidades) => new(true, entidades, null);

    public static EntidadesExtraidas Fallo(string titulo) => new(false, null, titulo);
}

// Análisis del texto reconocido en el navegador: clasificación y entidades.
public sealed record AnalisisCaptura(
    string TextoProcesado,
    ClasificacionIntent Clasificacion,
    EntidadesNlu? Entidades,
    ResultadoResolucionEjercicio? ResolucionEjercicio,
    string? FollowingExerciseText = null,
    IReadOnlyList<AnalisisCaptura>? FollowingCaptures = null);

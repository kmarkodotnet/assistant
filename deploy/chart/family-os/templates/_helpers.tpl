{{/*
Chart alapnév.
*/}}
{{- define "family-os.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/*
Teljes, erőforrás-nevekben használt prefix.
*/}}
{{- define "family-os.fullname" -}}
{{- if .Values.fullnameOverride -}}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- $name := default .Chart.Name .Values.nameOverride -}}
{{- if contains $name .Release.Name -}}
{{- .Release.Name | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- printf "%s-%s" .Release.Name $name | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}
{{- end -}}

{{- define "family-os.chart" -}}
{{- printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/*
Közös label-ek.
*/}}
{{- define "family-os.labels" -}}
helm.sh/chart: {{ include "family-os.chart" . }}
{{ include "family-os.selectorLabels" . }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end -}}

{{- define "family-os.selectorLabels" -}}
app.kubernetes.io/name: {{ include "family-os.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}

{{/*
Komponens-szintű selector label-ek (api/workers/web/postgres).
*/}}
{{- define "family-os.componentSelectorLabels" -}}
{{ include "family-os.selectorLabels" . }}
app.kubernetes.io/component: {{ .component }}
{{- end -}}

{{- define "family-os.componentLabels" -}}
{{ include "family-os.labels" . }}
app.kubernetes.io/component: {{ .component }}
{{- end -}}

{{/*
Image teljes referencia egy komponenshez. ctx = (dict "root" . "component" <values.api|values.workers|values.web>)
*/}}
{{- define "family-os.image" -}}
{{- $root := .root -}}
{{- $comp := .component -}}
{{- $tag := default $root.Chart.AppVersion $root.Values.image.tag -}}
{{- if $root.Values.image.registry -}}
{{- printf "%s/%s:%s" $root.Values.image.registry $comp.image.repository $tag -}}
{{- else -}}
{{- printf "%s:%s" $comp.image.repository $tag -}}
{{- end -}}
{{- end -}}

{{/*
ServiceAccount neve.
*/}}
{{- define "family-os.serviceAccountName" -}}
{{- if .Values.serviceAccount.create -}}
{{- default (include "family-os.fullname" .) .Values.serviceAccount.name -}}
{{- else -}}
{{- default "default" .Values.serviceAccount.name -}}
{{- end -}}
{{- end -}}

{{/*
Postgres host — beépített StatefulSet Service neve, vagy postgres.external=true esetén
a megadott külső host.
*/}}
{{- define "family-os.postgresHost" -}}
{{- if .Values.postgres.external -}}
{{- .Values.postgres.externalHost -}}
{{- else -}}
{{- printf "%s-postgres" (include "family-os.fullname" .) -}}
{{- end -}}
{{- end -}}

{{- define "family-os.postgresPort" -}}
{{- if .Values.postgres.external -}}
{{- .Values.postgres.externalPort -}}
{{- else -}}
{{- .Values.postgres.port -}}
{{- end -}}
{{- end -}}

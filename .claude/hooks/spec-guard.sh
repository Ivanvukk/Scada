#!/usr/bin/env bash
# PreToolUse guard for the specification subagents (urs-writer, fds-writer, sds-writer, spec-reviewer) and software-engineer.
#
# Claude Code pipes the pending tool call to this script as JSON on stdin.
# Exit 0 allows the call. Exit 2 blocks it, and the message on stderr is shown to the agent.
#
# Each agent profile defines:
#   WRITE_RE - ERE for repo-relative paths (forward slashes) the agent may create or edit.
#              Empty means the agent may not write anything.
#   READ_RE  - ERE for repo-relative paths the agent may read. Empty means anything inside the repo.
#
# Every path outside the repository and its git worktrees is always blocked.
#
#   BASH_ALLOW_RE - optional ERE every Bash command segment must match. Unset means Bash is not checked.
#
# Usage: .claude/hooks/spec-guard.sh <urs-writer|fds-writer|sds-writer|spec-reviewer|software-engineer|tester>
# Requires: bash, jq, GNU realpath.

set -uo pipefail

AGENT="${1:-}"

case "$AGENT" in
    urs-writer)
        WRITE_RE='^docs/requirements/([^/]+\.urs\.md|README\.md)$'
        READ_RE='\.md$'      # documents only, no code: keeps solutions out of the URS
        ;;
    fds-writer)
        WRITE_RE='^src/[^/]+/docs/specs/[^/]+\.fds\.md$'
        READ_RE='\.md$'      # documents only, no code: keeps design detail out of the FDS
        ;;
    sds-writer)
        WRITE_RE='^src/[^/]+/docs/specs/[^/]+\.sds\.md$'
        READ_RE=''           # needs the code to design against
        ;;
    spec-reviewer)
        WRITE_RE=''          # read-only
        READ_RE=''
        ;;
    software-engineer)
        # code, build files, tests and deployment only - never specs or other docs
        # src/<project>/ui/: TypeScript UI source (ADR-0003), but never node_modules/
        # src/Scada.ProductionUi/, src/Scada.UiShared/: Production UI and shared UI package (ADR-0008), owner decision 2026-12-25
        WRITE_RE='^(src/[^/]+/.*\.(cs|csproj)|src/[^/]+/(.+/)?(appsettings[^/]*\.json|Dockerfile)|src/[^/]+/ui/.+|src/Scada\.(ProductionUi|UiShared)/.+|tests/.+|deploy/.+|Directory\.(Build|Packages)\.props|[^/]+\.slnx?)$'
        DENY_WRITE_RE='(^|/)(docs|node_modules)/'
        READ_RE=''
        ;;
    tester)
        WRITE_RE=''          # read-only: reports findings, never fixes them
        READ_RE=''
        # Bash: each command segment must start with one of these
        BASH_ALLOW_RE='^(dotnet (build|test|restore)|dotnet format( [^ ]+)? .*--verify-no-changes|python3 tools/spec-trace\.py|git (diff|log|show|status)|grep|ls|wc|head|tail|cat|cd)( |$)'
        ;;
    *)
        echo "spec-guard: unknown agent '$AGENT' (expected urs-writer, fds-writer, sds-writer, spec-reviewer, software-engineer or tester)." >&2
        exit 2
        ;;
esac

block() {
    echo "[$AGENT] Blocked: $1" >&2
    exit 2
}

command -v jq >/dev/null 2>&1 || block 'jq is not installed, so the hook input cannot be checked.'

payload="$(cat)"
jq -e . >/dev/null 2>&1 <<<"$payload" || block 'could not parse the hook input.'

field() { jq -r "$1 // empty" <<<"$payload"; }

root="${CLAUDE_PROJECT_DIR:-$(field '.cwd')}"
[[ -n "$root" ]] || block 'could not determine the repository root.'
root="$(realpath -m -- "$root")"

# Every git worktree of this repository counts as the repository (for example a second
# checkout of main beside a refactoring branch). Paths are made relative to the worktree
# that holds them, so the per-agent patterns apply the same way in each worktree.
mapfile -t worktrees < <(git -C "$root" worktree list --porcelain 2>/dev/null | sed -n 's/^worktree //p')
[[ ${#worktrees[@]} -gt 0 ]] || worktrees=("$root")

# Prints the path relative to its worktree, with forward slashes ('' = worktree root).
# Returns 1 if the path is outside every worktree of the repository.
repo_path() {
    local path="$1" full best="" wt
    [[ -z "$path" ]] && { printf ''; return 0; }
    [[ "$path" == /* ]] || path="$root/$path"
    full="$(realpath -m -- "$path")"
    for wt in "${worktrees[@]}"; do
        wt="$(realpath -m -- "$wt")"
        if [[ "$full" == "$wt" || "$full" == "$wt"/* ]] && (( ${#wt} > ${#best} )); then
            best="$wt"
        fi
    done
    [[ -n "$best" ]] || return 1
    if [[ "$full" == "$best" ]]; then
        printf ''
        return 0
    fi
    printf '%s' "${full#"$best"/}"
}

tool="$(field '.tool_name')"

case "$tool" in

    # ---------- Writes ----------
    Write|Edit|MultiEdit|NotebookEdit)
        if [[ "$tool" == NotebookEdit ]]; then
            target="$(field '.tool_input.notebook_path')"
        else
            target="$(field '.tool_input.file_path')"
        fi

        [[ -n "$WRITE_RE" ]] || block "this agent is read-only and may not modify '$target'."
        rel="$(repo_path "$target")" || block "'$target' is outside the repository."
        if [[ -n "${DENY_WRITE_RE:-}" && "$rel" =~ $DENY_WRITE_RE ]]; then
            block "'$rel' is a document this agent may not write. Report the needed change to the caller instead."
        fi
        [[ "$rel" =~ $WRITE_RE ]] ||
            block "'$rel' is not a file this agent may write. Allowed pattern: $WRITE_RE. Report the needed change to the caller instead."
        exit 0
        ;;

    # ---------- Reads ----------
    Read)
        target="$(field '.tool_input.file_path')"
        rel="$(repo_path "$target")" || block "'$target' is outside the repository."
        if [[ -n "$READ_RE" && ! "$rel" =~ $READ_RE ]]; then
            block "this agent may not read '$rel'. Allowed pattern: $READ_RE."
        fi
        exit 0
        ;;

    Grep)
        target="$(field '.tool_input.path')"
        rel="$(repo_path "$target")" || block "'$target' is outside the repository."
        if [[ -n "$READ_RE" ]]; then
            MD_GLOB_RE='[.]md[}]?$'
            glob="$(field '.tool_input.glob')"
            type="$(field '.tool_input.type')"
            if [[ -n "$rel" && "$rel" =~ $READ_RE ]] ||
               [[ "$glob" =~ $MD_GLOB_RE ]] ||
               [[ "$type" == md || "$type" == markdown ]]; then
                exit 0
            fi
            block "searches must be limited to Markdown. Add glob: '**/*.md' to the Grep call."
        fi
        exit 0
        ;;

    Glob)
        target="$(field '.tool_input.path')"
        repo_path "$target" >/dev/null || block "'$target' is outside the repository."
        exit 0   # Glob only lists file names
        ;;

    Bash)
        [[ -n "${BASH_ALLOW_RE:-}" ]] || exit 0
        cmd="$(field '.tool_input.command')"
        # no command substitution anywhere, not even inside quotes
        SUBST_RE='(\$\(|`|<\()'
        [[ "$cmd" =~ $SUBST_RE ]] && block "command substitution is not allowed."
        # replace each quoted string as a whole (so | ; & > inside quotes are literal),
        # strip harmless fd redirections, then refuse any '>' left
        stripped="$(sed -E "s/'[^']*'|\"[^\"]*\"/Q/g; s/[0-9]*>&[0-9]+//g; s/[0-9]*> ?\/dev\/null//g" <<<"$cmd")"
        [[ "$stripped" == *'>'* ]] && block "output redirection is not allowed. Run the command without '>'."
        while IFS= read -r seg; do
            seg="$(sed -E 's/^[[:space:]]+|[[:space:]]+$//g' <<<"$seg")"
            [[ -z "$seg" ]] && continue
            [[ "$seg" =~ $BASH_ALLOW_RE ]] ||
                block "'$seg' is not an allowed command. Allowed: build, test, format --verify-no-changes, spec-trace, read-only git, and grep/ls/wc/head/tail/cat."
        done < <(sed -E 's/(&&|\|\||;|\||&|\n)/\n/g' <<<"$stripped")
        exit 0
        ;;

    *)
        exit 0   # other tools are already limited by the agent's 'tools' list
        ;;
esac

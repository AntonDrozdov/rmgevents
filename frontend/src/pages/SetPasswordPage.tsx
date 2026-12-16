import React, { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { RmgLogo } from "../components/RmgLogo";
import { useAuth } from "../contexts/AuthContext";
import { apiClient } from "../services/apiClient";

export const SetPasswordPage: React.FC = () => {
  const navigate = useNavigate();
  const { logout } = useAuth();
  const token = useMemo(() => new URLSearchParams(window.location.search).get("token") ?? "", []);
  const [login, setLogin] = useState("");
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [validating, setValidating] = useState(true);
  const [valid, setValid] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    window.history.replaceState({}, document.title, "/set-password");
    apiClient.validatePasswordSetup(token)
      .then((result) => {
        setValid(result.valid);
        setLogin(result.login ?? "");
      })
      .catch(() => setValid(false))
      .finally(() => setValidating(false));
  }, [token]);

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    setError("");
    if (password.length < 8) {
      setError("Пароль должен содержать не менее 8 символов.");
      return;
    }
    if (password !== confirmation) {
      setError("Пароли не совпадают.");
      return;
    }
    setSaving(true);
    try {
      await apiClient.setPassword(token, password);
      logout();
      navigate("/login", { replace: true, state: { passwordSet: true, login } });
    } catch {
      setError("Ссылка недействительна или уже использована. Запросите новую ссылку у администратора.");
      setValid(false);
    } finally {
      setSaving(false);
    }
  };

  return (
    <main className="login-page">
      <section className="login-card">
        <RmgLogo />
        <h1>Установка пароля</h1>
        {validating ? (
          <p className="muted">Проверяем ссылку...</p>
        ) : !valid ? (
          <div className="alert alert-error">Ссылка недействительна, истекла или уже использована.</div>
        ) : (
          <form className="form" onSubmit={submit}>
            <p className="muted">Логин: <strong>{login}</strong></p>
            <label className="field">
              <span>Новый пароль</span>
              <input type="password" value={password} onChange={(event) => setPassword(event.target.value)} minLength={8} disabled={saving} required />
            </label>
            <label className="field">
              <span>Повторите пароль</span>
              <input type="password" value={confirmation} onChange={(event) => setConfirmation(event.target.value)} minLength={8} disabled={saving} required />
            </label>
            {error && <div className="alert alert-error">{error}</div>}
            <button className="primary-button" type="submit" disabled={saving}>
              {saving ? "Сохраняем..." : "Установить пароль"}
            </button>
          </form>
        )}
      </section>
    </main>
  );
};

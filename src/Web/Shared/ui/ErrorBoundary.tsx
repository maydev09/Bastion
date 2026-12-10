import { Component, type ReactNode } from "react";

type Props = { fallback: ReactNode; children: ReactNode };

// Shows the fallback instead of its children when they fail to render or to start (React needs a class for this).
export class ErrorBoundary extends Component<Props, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  render() {
    return this.state.failed ? this.props.fallback : this.props.children;
  }
}

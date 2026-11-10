import { Component, ErrorInfo, ReactNode } from 'react';
import { AlertTriangle, RefreshCw } from 'lucide-react';

interface Props {
  children: ReactNode;
  /** Optional label shown in the error panel to identify which section failed */
  section?: string;
  /** Optional custom fallback UI */
  fallback?: ReactNode;
}

interface State {
  hasError: boolean;
  error: Error | null;
  errorInfo: ErrorInfo | null;
}

/**
 * ErrorBoundary — catches render errors in child subtrees and shows a
 * recovery UI instead of crashing the entire application.
 */
export class ErrorBoundary extends Component<Props, State> {
  constructor(props: Props) {
    super(props);
    this.state = { hasError: false, error: null, errorInfo: null };
  }

  static getDerivedStateFromError(error: Error): Partial<State> {
    return { hasError: true, error };
  }

  componentDidCatch(error: Error, errorInfo: ErrorInfo) {
    console.error('[ErrorBoundary] Caught error:', error, errorInfo);
    this.setState({ errorInfo });
  }

  private handleReset = () => {
    this.setState({ hasError: false, error: null, errorInfo: null });
  };

  render() {
    if (this.state.hasError) {
      if (this.props.fallback) {
        return this.props.fallback;
      }

      return (
        <div className="flex flex-col items-center justify-center h-full min-h-[200px] p-8 space-y-4 text-center">
          <div className="w-14 h-14 rounded-full bg-rose-500/10 flex items-center justify-center">
            <AlertTriangle size={28} className="text-rose-400" />
          </div>
          <div className="space-y-1">
            <h3 className="font-bold text-sm text-white">
              {this.props.section ? `"${this.props.section}" failed to load` : 'Something went wrong'}
            </h3>
            <p className="text-xs text-slate-400 max-w-xs">
              An unexpected error occurred in this section. Your other panels are still working.
            </p>
            {this.state.error && (
              <p className="text-[10px] font-mono text-rose-400 mt-2 bg-rose-950/30 px-3 py-1.5 rounded border border-rose-900/50 max-w-sm break-all">
                {this.state.error.message}
              </p>
            )}
          </div>
          <button
            type="button"
            onClick={this.handleReset}
            className="flex items-center gap-2 px-4 py-2 bg-slate-800 hover:bg-slate-700 text-slate-200 rounded-lg text-xs font-semibold transition-colors cursor-pointer border border-slate-700"
          >
            <RefreshCw size={12} />
            Try Again
          </button>
        </div>
      );
    }

    return this.props.children;
  }
}

export default ErrorBoundary;

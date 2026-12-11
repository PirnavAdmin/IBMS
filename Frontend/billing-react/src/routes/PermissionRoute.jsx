import { Navigate } from 'react-router-dom';
import { hasPermission, isCustomerPortalRole } from '../utils/permissionUtils';

export function PermissionRoute({ permission, denyCustomer = false, children }) {
  const isCustomer = isCustomerPortalRole();
  if ((denyCustomer && isCustomer) || !hasPermission(permission)) {
    return <Navigate to={isCustomer ? '/portal/products' : '/dashboard'} replace />;
  }
  return children;
}
